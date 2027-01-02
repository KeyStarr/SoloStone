"""Cross-platform, cross-worktree local test execution queue for tests/run.py.

Serializes concurrent local runs of `tests/run.py` across all git worktrees of
the same repository so parallel sessions do not thrash CPU and disk. Separate
repositories hash to separate lock directories and never block each other.

Design:
- Execution exclusion is backed by an OS kernel lock (`fcntl.flock` on Unix,
  `msvcrt.locking` on Windows) on a persistent `slot.lock` file that is never
  unlinked. If the holder crashes or receives SIGKILL, the kernel releases the
  slot immediately.
- FIFO ordering uses per-waiter ticket files under `tickets/`, each holding its
  own OS kernel lock. Acquisition, holder metadata publication, release,
  re-entrancy verification, and ticket allocation/pruning all serialize under
  a short-lived `queue.lock` mutex (which never blocks on another lock).
- Waiters probe preceding tickets and prune any unlocked (crashed/SIGKILL'd)
  tickets so a dead waiter can never wedge the queue; persistently unreadable
  tickets fail loudly with recovery guidance instead of hanging forever.
- All lock file descriptors are explicitly marked non-inheritable (`O_CLOEXEC`
  / `os.set_inheritable(fd, False)`) so child processes cannot hold the lock
  after the runner exits.
- Nested/re-entrant runs inherit `SOLOSTONE_TEST_QUEUE_TOKEN` and verify under
  `queue.lock` that the live `holder.json` matches the token while `slot.lock`
  is held, preventing self-deadlock without trusting stale tokens during
  SIGKILL handoff.
"""
from contextlib import contextmanager
from datetime import datetime, timezone
import errno
import hashlib
import json
import os
from pathlib import Path
import signal
import sys
import tempfile
import threading
import time
import uuid

NO_QUEUE_ENV = 'SOLOSTONE_NO_TEST_QUEUE'
TOKEN_ENV = 'SOLOSTONE_TEST_QUEUE_TOKEN'
QUEUE_DIR_ENV = 'SOLOSTONE_TEST_QUEUE_DIR'

_TRUTHY = frozenset({'1', 'true', 'yes', 'on'})
_ACTIVE_LOCK = threading.Lock()
_ACTIVE_TOKENS: set[str] = set()
_PROBE_RETRY_SECONDS = 0.25


class QueueError(RuntimeError):
    """Raised when queue state cannot be inspected safely (e.g. unreadable stale lock/ticket)."""


class QueueInterrupted(BaseException):
    """Raised when SIGTERM interrupts a process waiting for or holding the queue."""

    def __init__(self, signum: int):
        self.signum = signum
        super().__init__(f'interrupted by signal {signum}')


def env_disables_queue(env=None) -> bool:
    source = os.environ if env is None else env
    value = (source.get(NO_QUEUE_ENV) or '').strip().lower()
    return value in _TRUTHY


def resolve_git_common_dir(repo_root: Path) -> Path:
    """Resolve the shared git common directory across main checkouts and linked worktrees."""
    root = Path(os.path.realpath(repo_root))
    dot_git = root / '.git'
    if dot_git.is_dir():
        return Path(os.path.realpath(dot_git))
    if dot_git.is_file():
        try:
            text = dot_git.read_text(encoding='utf-8', errors='replace')
        except OSError:
            return root
        for line in text.splitlines():
            stripped = line.strip()
            if stripped.lower().startswith('gitdir:'):
                raw_gitdir = stripped.split(':', 1)[1].strip()
                if not raw_gitdir:
                    break
                git_dir = Path(raw_gitdir)
                if not git_dir.is_absolute():
                    git_dir = root / git_dir
                git_dir = Path(os.path.realpath(git_dir))
                commondir_file = git_dir / 'commondir'
                if commondir_file.is_file():
                    try:
                        raw_common = commondir_file.read_text(encoding='utf-8', errors='replace').strip()
                    except OSError:
                        raw_common = ''
                    if raw_common:
                        common_dir = Path(raw_common)
                        if not common_dir.is_absolute():
                            common_dir = git_dir / common_dir
                        return Path(os.path.realpath(common_dir))
                return git_dir
    return root


def repo_queue_key(repo_root: Path) -> str:
    common_dir = resolve_git_common_dir(repo_root)
    canonical = os.path.normcase(os.path.realpath(common_dir))
    return hashlib.sha256(canonical.encode('utf-8')).hexdigest()[:16]


def _temp_fallback_base() -> Path:
    if os.name == 'nt':
        return Path(tempfile.gettempdir()) / 'solostone-test-queue'
    uid = os.getuid() if hasattr(os, 'getuid') else 'user'
    return Path(tempfile.gettempdir()) / f'solostone-test-queue-{uid}'


def default_queue_base_dir(env=None) -> Path:
    source = os.environ if env is None else env
    override = (source.get(QUEUE_DIR_ENV) or '').strip()
    if override:
        return Path(override).expanduser()
    if os.name == 'nt':
        local_app_data = (source.get('LOCALAPPDATA') or '').strip()
        if local_app_data:
            return Path(local_app_data) / 'solostone' / 'test-queue'
        return _temp_fallback_base()
    xdg_cache = (source.get('XDG_CACHE_HOME') or '').strip()
    if xdg_cache:
        return Path(xdg_cache).expanduser() / 'solostone' / 'test-queue'
    try:
        home = Path.home()
    except RuntimeError:
        home = None
    if home is not None:
        return home / '.cache' / 'solostone' / 'test-queue'
    return _temp_fallback_base()


def resolve_queue_dir(repo_root: Path, *, queue_dir: Path | None = None, env=None) -> Path:
    """Return the canonical lock directory for `repo_root`, creating it if needed."""
    if queue_dir is not None:
        target = Path(queue_dir).expanduser()
        target.mkdir(parents=True, exist_ok=True)
        return Path(os.path.realpath(target))
    key = repo_queue_key(repo_root)
    base = default_queue_base_dir(env)
    target = base / key
    try:
        target.mkdir(parents=True, exist_ok=True)
        return Path(os.path.realpath(target))
    except OSError:
        fallback_base = _temp_fallback_base()
        fallback_base.mkdir(parents=True, exist_ok=True)
        if os.name != 'nt':
            try:
                os.chmod(fallback_base, 0o700)
            except OSError:
                pass
        fallback = fallback_base / key
        fallback.mkdir(parents=True, exist_ok=True)
        return Path(os.path.realpath(fallback))


def _open_lock_fd(path: Path, *, exclusive_create: bool = False) -> int:
    flags = os.O_RDWR | os.O_CREAT | getattr(os, 'O_CLOEXEC', 0) | getattr(os, 'O_BINARY', 0)
    if exclusive_create:
        flags |= os.O_EXCL
    fd = os.open(os.fspath(path), flags, 0o600)
    try:
        os.set_inheritable(fd, False)
    except BaseException:
        os.close(fd)
        raise
    return fd


def _open_existing_for_probe(path: Path, label: str, *, retry_seconds: float = _PROBE_RETRY_SECONDS) -> int | None:
    """Open an existing lock/ticket file for probing, retrying transient sharing errors."""
    flags = os.O_RDWR | getattr(os, 'O_CLOEXEC', 0) | getattr(os, 'O_BINARY', 0)
    deadline = time.monotonic() + retry_seconds
    last_error: PermissionError | None = None
    while True:
        try:
            fd = os.open(os.fspath(path), flags)
        except FileNotFoundError:
            return None
        except PermissionError as error:
            last_error = error
            if time.monotonic() >= deadline:
                raise QueueError(
                    f'cannot inspect {label} {path}: {last_error} '
                    f'(fix permissions or remove the stale file, or pass --no-queue)'
                ) from last_error
            time.sleep(0.02)
            continue
        try:
            os.set_inheritable(fd, False)
        except BaseException:
            os.close(fd)
            raise
        return fd


def _try_lock_fd(fd: int) -> bool:
    if os.name == 'nt':
        import msvcrt

        # Windows _locking supports locking byte 0 directly even on an empty file,
        # avoiding any write-into-locked-byte race on first use.
        os.lseek(fd, 0, os.SEEK_SET)
        try:
            msvcrt.locking(fd, msvcrt.LK_NBLCK, 1)
            return True
        except OSError as error:
            if error.errno in (errno.EACCES, errno.EDEADLK, errno.EAGAIN, errno.EWOULDBLOCK):
                return False
            raise
    else:
        import fcntl

        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            return True
        except BlockingIOError:
            return False
        except OSError as error:
            if error.errno in (errno.EACCES, errno.EAGAIN, errno.EWOULDBLOCK):
                return False
            raise


def _unlock_fd(fd: int) -> None:
    if os.name == 'nt':
        import msvcrt

        try:
            os.lseek(fd, 0, os.SEEK_SET)
            msvcrt.locking(fd, msvcrt.LK_UNLCK, 1)
        except OSError:
            pass
    else:
        import fcntl

        try:
            fcntl.flock(fd, fcntl.LOCK_UN)
        except OSError:
            pass


def _close_locked_fd(fd: int | None) -> None:
    if fd is None:
        return
    try:
        _unlock_fd(fd)
    finally:
        try:
            os.close(fd)
        except OSError:
            pass


def _close_unlocked_fd(fd: int | None) -> None:
    if fd is None:
        return
    try:
        os.close(fd)
    except OSError:
        pass


@contextmanager
def _queue_mutex(lock_path: Path, *, timeout: float | None = None):
    """Short-lived kernel mutex serializing slot handoff, holder metadata, and tickets."""
    fd = _open_lock_fd(lock_path)
    locked = False
    deadline = None if timeout is None else time.monotonic() + timeout
    try:
        while True:
            if _try_lock_fd(fd):
                locked = True
                break
            if deadline is not None and time.monotonic() >= deadline:
                raise TimeoutError(f'timed out waiting for queue mutex {lock_path}')
            time.sleep(0.005)
        yield
    finally:
        if locked:
            _close_locked_fd(fd)
        else:
            _close_unlocked_fd(fd)


@contextmanager
def defer_signals():
    """Defer SIGINT/SIGTERM delivery until cleanup or registration completes (main thread only)."""
    if threading.current_thread() is not threading.main_thread():
        yield
        return
    deferred: list[tuple[int, object]] = []
    saved: dict[int, object] = {}

    def _record(signum, frame):
        if not deferred:
            deferred.append((signum, frame))

    candidates = [signal.SIGINT]
    if hasattr(signal, 'SIGTERM'):
        candidates.append(signal.SIGTERM)
    for sig in candidates:
        try:
            prev = signal.getsignal(sig)
        except (ValueError, OSError):
            continue
        if prev != signal.SIG_IGN:
            saved[sig] = prev
            try:
                signal.signal(sig, _record)
            except (ValueError, OSError):
                saved.pop(sig, None)
    exc_in_body = False
    try:
        yield
    except BaseException:
        exc_in_body = True
        raise
    finally:
        for sig, prev in saved.items():
            try:
                signal.signal(sig, prev)
            except (ValueError, OSError):
                pass
        if deferred and not exc_in_body and sys.exc_info()[0] is None:
            signum, frame = deferred[0]
            handler = saved.get(signum)
            if callable(handler):
                handler(signum, frame)
            elif signum == signal.SIGINT:
                raise KeyboardInterrupt()
            elif hasattr(signal, 'SIGTERM') and signum == signal.SIGTERM:
                raise QueueInterrupted(signum)


_defer_signals = defer_signals


def _atomic_write_text(path: Path, text: str) -> None:
    tmp = path.with_name(f'.{path.name}.{os.getpid()}.{uuid.uuid4().hex[:8]}.tmp')
    try:
        flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, 'O_CLOEXEC', 0)
        fd = os.open(os.fspath(tmp), flags, 0o600)
        try:
            os.set_inheritable(fd, False)
            handle = os.fdopen(fd, 'w', encoding='utf-8')
        except BaseException:
            os.close(fd)
            raise
        with handle:
            handle.write(text)
        for attempt in range(5):
            try:
                os.replace(tmp, path)
                return
            except PermissionError:
                if os.name != 'nt' or attempt == 4:
                    raise
                time.sleep(0.01)
    finally:
        try:
            tmp.unlink(missing_ok=True)
        except OSError:
            pass


def read_holder(holder_path: Path) -> dict | None:
    for attempt in range(3):
        try:
            data = json.loads(holder_path.read_text(encoding='utf-8'))
            return data if isinstance(data, dict) else None
        except FileNotFoundError:
            return None
        except PermissionError:
            if os.name == 'nt' and attempt < 2:
                time.sleep(0.01)
                continue
            return None
        except (OSError, ValueError):
            return None
    return None


def _list_tickets(tickets_dir: Path) -> list[Path]:
    try:
        entries = [
            entry for entry in tickets_dir.iterdir()
            if entry.name.endswith('.ticket') and not entry.name.startswith('.')
        ]
    except FileNotFoundError:
        return []
    entries.sort(key=lambda path: path.name)
    return entries


def _parse_ticket_seq(name: str) -> int:
    head = name.split('-', 1)[0]
    try:
        return int(head)
    except ValueError:
        return 0


def _allocate_ticket_name(queue_dir: Path, tickets_dir: Path) -> str:
    seq_path = queue_dir / 'seq'
    current = 0
    try:
        current = int(seq_path.read_text(encoding='utf-8').strip())
    except (OSError, ValueError):
        current = 0
    existing = _list_tickets(tickets_dir)
    if existing:
        current = max(current, max(_parse_ticket_seq(path.name) for path in existing))
    nxt = current + 1
    _atomic_write_text(seq_path, f'{nxt}\n')
    return f'{nxt:020d}-{os.getpid():08d}-{uuid.uuid4().hex[:8]}.ticket'


def _probe_and_prune_ticket(ticket_path: Path) -> bool:
    """Return True if a live waiter holds the ticket's kernel lock; else unlink it and return False.

    Caller must hold `queue.lock`.
    """
    fd = _open_existing_for_probe(ticket_path, 'queue ticket')
    if fd is None:
        return False
    locked = False
    try:
        locked = _try_lock_fd(fd)
        if not locked:
            return True
    finally:
        if locked:
            if os.name != 'nt':
                try:
                    ticket_path.unlink(missing_ok=True)
                except OSError:
                    pass
            _close_locked_fd(fd)
        else:
            _close_unlocked_fd(fd)
    if os.name == 'nt':
        try:
            ticket_path.unlink(missing_ok=True)
        except OSError:
            pass
    return False


def _is_slot_locked(slot_path: Path) -> bool:
    fd = _open_existing_for_probe(slot_path, 'queue slot lock')
    if fd is None:
        return False
    try:
        if _try_lock_fd(fd):
            _close_locked_fd(fd)
            return False
        _close_unlocked_fd(fd)
        return True
    except BaseException:
        _close_unlocked_fd(fd)
        raise


def _is_reentrant_locked(queue_dir: Path, token: str) -> bool:
    """Verify re-entrancy while caller holds `queue.lock`."""
    holder = read_holder(queue_dir / 'holder.json')
    if not holder or holder.get('token') != token:
        return False
    with _ACTIVE_LOCK:
        if token in _ACTIVE_TOKENS:
            return True
    return _is_slot_locked(queue_dir / 'slot.lock')


def is_reentrant(queue_dir: Path, env=None) -> bool:
    """Return True if the caller inherited the active lock token of a live holder for `queue_dir`."""
    source = os.environ if env is None else env
    token = (source.get(TOKEN_ENV) or '').strip()
    if not token:
        return False
    if not queue_dir.is_dir() or not (queue_dir / 'slot.lock').exists():
        return False
    with _queue_mutex(queue_dir / 'queue.lock'):
        return _is_reentrant_locked(queue_dir, token)


def format_holder(holder: dict | None) -> str:
    if not holder:
        return 'unknown process'
    parts = [f'pid {holder.get("pid", "?")}']
    worktree = holder.get('worktree')
    if worktree:
        parts.append(f'worktree {worktree}')
    suites = holder.get('suites')
    if suites:
        parts.append(f'suites: {suites}')
    started_at = holder.get('started_at')
    if started_at:
        parts.append(f'started {started_at}')
    return ', '.join(parts)


class LocalTestQueue:
    """Context manager that serializes local test runs across worktrees of the same repo."""

    def __init__(
        self,
        repo_root: Path,
        *,
        suites_label: str = '',
        queue_dir: Path | None = None,
        env: dict[str, str] | None = None,
        stderr=None,
        poll_interval: float = 0.05,
        heartbeat_seconds: float = 30.0,
        bypass: bool = False,
    ):
        self.repo_root = Path(os.path.realpath(repo_root))
        self.suites_label = suites_label
        self._explicit_queue_dir = queue_dir
        self._env = env
        self._stderr = stderr
        self.poll_interval = max(0.01, float(poll_interval))
        self.heartbeat_seconds = max(0.05, float(heartbeat_seconds))
        self.bypass = bool(bypass)

        self.queue_dir: Path | None = None
        self.tickets_dir: Path | None = None
        self.slot_lock_path: Path | None = None
        self.queue_lock_path: Path | None = None
        self.holder_path: Path | None = None

        self.acquired = False
        self.bypassed = False
        self.reentrant = False
        self.waited = False
        self.wait_seconds = 0.0

        self._depth = 0
        self._slot_fd: int | None = None
        self._ticket_fd: int | None = None
        self._ticket_path: Path | None = None
        self._token: str | None = None
        self._prev_env_token: str | None = None
        self._prev_sigterm = None
        self._sigterm_installed = False

    @property
    def token(self) -> str | None:
        return self._token

    def _out(self):
        return sys.stderr if self._stderr is None else self._stderr

    def _install_sigterm(self) -> None:
        if self._sigterm_installed or not hasattr(signal, 'SIGTERM'):
            return
        if threading.current_thread() is not threading.main_thread():
            return
        current = signal.getsignal(signal.SIGTERM)
        if current != signal.SIG_DFL:
            return

        def _handle_sigterm(signum, _frame):
            raise QueueInterrupted(signum)

        self._prev_sigterm = signal.signal(signal.SIGTERM, _handle_sigterm)
        self._sigterm_installed = True

    def _restore_sigterm(self) -> None:
        if not self._sigterm_installed:
            return
        self._sigterm_installed = False
        try:
            signal.signal(signal.SIGTERM, self._prev_sigterm)
        except (ValueError, OSError):
            pass
        self._prev_sigterm = None

    def _emit_waiting(self, *, pos: int, holder: dict | None, elapsed: float | None) -> None:
        info = format_holder(holder)
        if elapsed is None:
            line = (
                f'run.py: waiting for local test queue '
                f'(position {pos}; held by {info}) [use --no-queue to bypass]\n'
            )
        else:
            line = (
                f'run.py: still waiting for local test queue '
                f'({elapsed:.1f}s elapsed, position {pos}; held by {info})\n'
            )
        stream = self._out()
        stream.write(line)
        stream.flush()

    def _emit_acquired(self, elapsed: float) -> None:
        stream = self._out()
        stream.write(f'run.py: acquired local test queue after {elapsed:.1f}s\n')
        stream.flush()

    def _write_holder_and_activate(self) -> None:
        """Publish holder metadata and active token. Caller holds both `slot.lock` and `queue.lock`."""
        assert self.queue_dir is not None and self.holder_path is not None
        token = f'{self.queue_dir.name}:{os.getpid()}:{uuid.uuid4().hex[:12]}'
        now_utc = datetime.now(timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')
        payload = {
            'token': token,
            'pid': os.getpid(),
            'worktree': self.repo_root.name,
            'root': str(self.repo_root),
            'suites': self.suites_label,
            'started_at': now_utc,
            'started_epoch': time.time(),
        }
        _atomic_write_text(self.holder_path, json.dumps(payload, indent=2) + '\n')
        self._token = token
        with _ACTIVE_LOCK:
            _ACTIVE_TOKENS.add(token)
        if self._env is None:
            self._prev_env_token = os.environ.get(TOKEN_ENV)
            os.environ[TOKEN_ENV] = token
        self.acquired = True

    def _position_locked(self) -> int:
        """Return 1-based queue position while pruning dead preceding tickets. Caller holds `queue.lock`."""
        assert self.tickets_dir is not None and self._ticket_path is not None
        my_name = self._ticket_path.name
        ahead = 0
        for ticket in _list_tickets(self.tickets_dir):
            if ticket.name >= my_name:
                break
            if _probe_and_prune_ticket(ticket):
                ahead += 1
        return ahead + 1

    def _unlink_ticket_locked(self) -> None:
        """Close and unlink our ticket file. Caller holds `queue.lock`."""
        ticket_fd = self._ticket_fd
        ticket_path = self._ticket_path
        self._ticket_fd = None
        self._ticket_path = None
        if ticket_fd is None and ticket_path is None:
            return
        try:
            if os.name != 'nt' and ticket_path is not None:
                try:
                    ticket_path.unlink(missing_ok=True)
                except OSError:
                    pass
        finally:
            _close_locked_fd(ticket_fd)
        if os.name == 'nt' and ticket_path is not None:
            try:
                ticket_path.unlink(missing_ok=True)
            except OSError:
                pass

    def _remove_ticket(self, *, best_effort: bool = False) -> None:
        if self._ticket_fd is None and self._ticket_path is None:
            return
        try:
            assert self.queue_lock_path is not None
            with _queue_mutex(self.queue_lock_path, timeout=0.5 if best_effort else None):
                self._unlink_ticket_locked()
        except BaseException:
            ticket_fd = self._ticket_fd
            ticket_path = self._ticket_path
            self._ticket_fd = None
            self._ticket_path = None
            try:
                _close_locked_fd(ticket_fd)
            finally:
                if ticket_path is not None:
                    try:
                        ticket_path.unlink(missing_ok=True)
                    except OSError:
                        pass
            if not best_effort:
                raise

    def _clear_holder_locked(self, token: str | None) -> None:
        if token is None or self.holder_path is None:
            return
        holder = read_holder(self.holder_path)
        if holder and holder.get('token') == token:
            try:
                self.holder_path.unlink(missing_ok=True)
            except OSError:
                pass

    def acquire(self) -> 'LocalTestQueue':
        if self._depth > 0:
            self._depth += 1
            return self

        self.acquired = False
        self.bypassed = False
        self.reentrant = False
        self.waited = False
        self.wait_seconds = 0.0

        if self.bypass:
            self.bypassed = True
            self._depth = 1
            return self

        self.queue_dir = resolve_queue_dir(self.repo_root, queue_dir=self._explicit_queue_dir, env=self._env)
        self.tickets_dir = self.queue_dir / 'tickets'
        self.tickets_dir.mkdir(parents=True, exist_ok=True)
        self.slot_lock_path = self.queue_dir / 'slot.lock'
        self.queue_lock_path = self.queue_dir / 'queue.lock'
        self.holder_path = self.queue_dir / 'holder.json'

        if is_reentrant(self.queue_dir, env=self._env):
            self.bypassed = True
            self.reentrant = True
            self._depth = 1
            return self

        self._install_sigterm()
        slot_fd: int | None = None
        try:
            slot_fd = _open_lock_fd(self.slot_lock_path)
            acquired_fast = False
            with _queue_mutex(self.queue_lock_path):
                live_ahead = 0
                for ticket in _list_tickets(self.tickets_dir):
                    if _probe_and_prune_ticket(ticket):
                        live_ahead += 1
                if live_ahead == 0 and _try_lock_fd(slot_fd):
                    self._slot_fd = slot_fd
                    slot_fd = None
                    self._write_holder_and_activate()
                    self._depth = 1
                    acquired_fast = True
                else:
                    ticket_name = _allocate_ticket_name(self.queue_dir, self.tickets_dir)
                    ticket_path = self.tickets_dir / ticket_name
                    ticket_fd = _open_lock_fd(ticket_path, exclusive_create=True)
                    try:
                        if not _try_lock_fd(ticket_fd):
                            raise RuntimeError(f'failed to lock newly created ticket {ticket_path}')
                    except BaseException:
                        _close_unlocked_fd(ticket_fd)
                        try:
                            ticket_path.unlink(missing_ok=True)
                        except OSError:
                            pass
                        raise
                    self._ticket_fd = ticket_fd
                    self._ticket_path = ticket_path
                    initial_pos = live_ahead + 1

            if acquired_fast:
                return self

            self.waited = True
            wait_started = time.monotonic()
            holder = read_holder(self.holder_path)
            self._emit_waiting(pos=initial_pos, holder=holder, elapsed=None)
            last_notice = wait_started
            last_holder_token = holder.get('token') if holder else None

            while True:
                acquired_now = False
                with _queue_mutex(self.queue_lock_path):
                    pos = self._position_locked()
                    if pos == 1 and _try_lock_fd(slot_fd):
                        self._slot_fd = slot_fd
                        slot_fd = None
                        self._write_holder_and_activate()
                        self._unlink_ticket_locked()
                        self._depth = 1
                        acquired_now = True
                if acquired_now:
                    self.wait_seconds = time.monotonic() - wait_started
                    self._emit_acquired(self.wait_seconds)
                    return self
                now = time.monotonic()
                holder = read_holder(self.holder_path)
                holder_token = holder.get('token') if holder else None
                if (now - last_notice) >= self.heartbeat_seconds or (
                    holder_token is not None and holder_token != last_holder_token
                ):
                    self._emit_waiting(pos=pos, holder=holder, elapsed=now - wait_started)
                    last_notice = now
                    last_holder_token = holder_token
                time.sleep(self.poll_interval)
        except BaseException:
            if slot_fd is not None:
                _close_unlocked_fd(slot_fd)
            self._depth = 0
            self.release()
            raise

    def _release_resources(self) -> None:
        token = self._token
        slot_fd = self._slot_fd
        try:
            try:
                if slot_fd is not None:
                    try:
                        if self.queue_lock_path is not None:
                            with _queue_mutex(self.queue_lock_path, timeout=0.5):
                                self._clear_holder_locked(token)
                                _close_locked_fd(slot_fd)
                                slot_fd = None
                                self._slot_fd = None
                        else:
                            self._clear_holder_locked(token)
                    finally:
                        if slot_fd is not None:
                            _close_locked_fd(slot_fd)
                            self._slot_fd = None
            finally:
                if token is not None:
                    with _ACTIVE_LOCK:
                        _ACTIVE_TOKENS.discard(token)
                    if self._env is None:
                        if self._prev_env_token is None:
                            os.environ.pop(TOKEN_ENV, None)
                        else:
                            os.environ[TOKEN_ENV] = self._prev_env_token
                    self._token = None
                    self._prev_env_token = None
        finally:
            try:
                if self._ticket_fd is not None or self._ticket_path is not None:
                    self._remove_ticket(best_effort=True)
            finally:
                self.acquired = False

    def release(self) -> None:
        if self._depth > 1:
            self._depth -= 1
            return
        self._depth = 0
        try:
            with _defer_signals():
                self._release_resources()
        finally:
            self._restore_sigterm()

    def __enter__(self) -> 'LocalTestQueue':
        return self.acquire()

    def __exit__(self, _exc_type, _exc, _tb) -> None:
        self.release()
