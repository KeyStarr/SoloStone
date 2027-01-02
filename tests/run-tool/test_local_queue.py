"""Tests for the cross-platform, cross-worktree local test execution queue."""
import importlib.util
import io
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]
QUEUE_MODULE_PATH = ROOT / 'tests' / 'local_queue.py'
RUN_PY_PATH = ROOT / 'tests' / 'run.py'


def load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


local_queue = load_module('solostone_local_queue', QUEUE_MODULE_PATH)
suite_runner = load_module('solostone_run_py_queue_test', RUN_PY_PATH)


def _clean_env(extra=None):
    env = dict(os.environ)
    env.pop(local_queue.NO_QUEUE_ENV, None)
    env.pop(local_queue.TOKEN_ENV, None)
    env.pop(local_queue.QUEUE_DIR_ENV, None)
    if extra:
        env.update(extra)
    return env


def _wait_for_path(path: Path, timeout: float = 10.0) -> bool:
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if path.exists():
            return True
        time.sleep(0.02)
    return path.exists()


def _wait_for_text(path: Path, substring: str, timeout: float = 10.0) -> bool:
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if path.is_file():
            try:
                if substring in path.read_text(encoding='utf-8', errors='replace'):
                    return True
            except OSError:
                pass
        time.sleep(0.02)
    return path.is_file() and substring in path.read_text(encoding='utf-8', errors='replace')


# Helper snippet executed in subprocesses; loads tests/local_queue.py directly so it works under -I.
_WORKER_SCRIPT = r"""
import importlib.util, json, os, pathlib, subprocess, sys, time

cfg = json.loads(sys.argv[1])
spec = importlib.util.spec_from_file_location('lq', cfg['module'])
lq = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lq)

repo_root = pathlib.Path(cfg['repo_root'])
queue_dir = pathlib.Path(cfg['queue_dir']) if cfg.get('queue_dir') else None
entered_file = pathlib.Path(cfg['entered']) if cfg.get('entered') else None
release_file = pathlib.Path(cfg['release']) if cfg.get('release') else None
result_file = pathlib.Path(cfg['result']) if cfg.get('result') else None

try:
    with lq.LocalTestQueue(
        repo_root,
        suites_label=cfg.get('suites', 'unit'),
        queue_dir=queue_dir,
        poll_interval=cfg.get('poll_interval', 0.02),
        heartbeat_seconds=cfg.get('heartbeat_seconds', 30.0),
        bypass=cfg.get('bypass', False),
    ) as q:
        enter_ts = time.time()
        slot_inheritable = None
        if q._slot_fd is not None:
            slot_inheritable = os.get_inheritable(q._slot_fd)
        child_pid = None
        if cfg.get('spawn_stray_seconds'):
            popen_kwargs = {'close_fds': False}
            if os.name != 'nt':
                popen_kwargs.update(
                    stdin=subprocess.DEVNULL,
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                )
            child = subprocess.Popen(
                [sys.executable, '-I', '-c', f'import time; time.sleep({float(cfg["spawn_stray_seconds"])})'],
                **popen_kwargs,
            )
            child_pid = child.pid
        if entered_file:
            entered_file.write_text(json.dumps({
                'pid': os.getpid(),
                'child_pid': child_pid,
                'slot_inheritable': slot_inheritable,
                'enter': enter_ts,
                'reentrant': q.reentrant,
                'bypassed': q.bypassed,
                'waited': q.waited,
                'token': q.token,
            }), encoding='utf-8')
        if cfg.get('nested_result'):
            nested_cfg = dict(
                module=cfg['module'],
                repo_root=cfg['repo_root'],
                queue_dir=cfg.get('queue_dir'),
                result=cfg['nested_result'],
                suites='nested',
            )
            nested = subprocess.run(
                [sys.executable, '-I', '-c', cfg['script'], json.dumps(nested_cfg)],
                env=dict(os.environ),
                capture_output=True,
                text=True,
                timeout=10,
            )
            if nested.returncode != 0:
                sys.stderr.write(nested.stderr)
                sys.exit(nested.returncode)
        if cfg.get('hold_seconds'):
            time.sleep(float(cfg['hold_seconds']))
        if release_file:
            while not release_file.exists():
                time.sleep(0.02)
        exit_ts = time.time()
        if result_file:
            result_file.write_text(json.dumps({
                'pid': os.getpid(),
                'child_pid': child_pid,
                'slot_inheritable': slot_inheritable,
                'enter': enter_ts,
                'exit': exit_ts,
                'reentrant': q.reentrant,
                'bypassed': q.bypassed,
                'waited': q.waited,
                'token': q.token,
            }), encoding='utf-8')
except KeyboardInterrupt:
    sys.exit(130)
except lq.QueueInterrupted as err:
    sys.exit(128 + err.signum)
"""


class LocalQueueScopeTests(unittest.TestCase):
    def test_worktrees_and_symlinks_share_one_key_and_other_repos_differ(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp)
            repo_a = base / 'repo-a'
            (repo_a / '.git' / 'worktrees' / 'wt1').mkdir(parents=True)
            (repo_a / '.git' / 'worktrees' / 'wt1' / 'commondir').write_text('../..\n', encoding='utf-8')

            wt1 = base / 'wt-feature'
            wt1.mkdir()
            (wt1 / '.git').write_text(f'gitdir: {repo_a / ".git" / "worktrees" / "wt1"}\n', encoding='utf-8')

            (repo_a / '.git' / 'worktrees' / 'wt2').mkdir(parents=True)
            (repo_a / '.git' / 'worktrees' / 'wt2' / 'commondir').write_text(
                f'{(repo_a / ".git").resolve()}\n', encoding='utf-8'
            )
            wt2 = base / 'wt-relative'
            wt2.mkdir()
            rel_gitdir = os.path.relpath(repo_a / '.git' / 'worktrees' / 'wt2', wt2)
            (wt2 / '.git').write_text(f'gitdir: {rel_gitdir}\n', encoding='utf-8')

            repo_b = base / 'repo-b'
            (repo_b / '.git').mkdir(parents=True)

            non_git = base / 'plain-folder'
            non_git.mkdir()

            key_a = local_queue.repo_queue_key(repo_a)
            self.assertEqual(key_a, local_queue.repo_queue_key(wt1))
            self.assertEqual(key_a, local_queue.repo_queue_key(wt2))
            self.assertNotEqual(key_a, local_queue.repo_queue_key(repo_b))
            self.assertNotEqual(key_a, local_queue.repo_queue_key(non_git))

            wt_link = base / 'wt-symlink'
            try:
                os.symlink(wt1, wt_link, target_is_directory=True)
            except OSError:
                pass
            else:
                self.assertEqual(key_a, local_queue.repo_queue_key(wt_link))

            cache_dir = base / 'cache'
            qdir = local_queue.resolve_queue_dir(wt1, env={local_queue.QUEUE_DIR_ENV: str(cache_dir)})
            self.assertEqual(qdir, Path(os.path.realpath(cache_dir)) / key_a)
            self.assertFalse(str(qdir).startswith(os.path.realpath(repo_a)))
            self.assertFalse(str(qdir).startswith(os.path.realpath(wt1)))

    def test_env_disables_queue_values(self):
        for truthy in ('1', 'true', 'TRUE', 'yes', 'on', ' 1 '):
            self.assertTrue(local_queue.env_disables_queue({local_queue.NO_QUEUE_ENV: truthy}), truthy)
        for falsy in ('', '0', 'false', 'no', 'off'):
            self.assertFalse(local_queue.env_disables_queue({local_queue.NO_QUEUE_ENV: falsy}), falsy)


class LocalQueueConcurrencyTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.base = Path(self.temp.name)
        self.queue_dir = self.base / 'queue'
        self.wt_a = self.base / 'wt-alpha'
        self.wt_b = self.base / 'wt-beta'
        self.wt_c = self.base / 'wt-gamma'
        for wt in (self.wt_a, self.wt_b, self.wt_c):
            wt.mkdir()
        self._procs: list[subprocess.Popen] = []
        self._handles: list = []

    def tearDown(self):
        for proc in self._procs:
            if proc.poll() is None:
                try:
                    proc.kill()
                except OSError:
                    pass
                try:
                    proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    pass
            for stream in (proc.stdout, proc.stderr):
                if stream is not None:
                    try:
                        stream.close()
                    except OSError:
                        pass
        for handle in self._handles:
            try:
                handle.close()
            except OSError:
                pass
        self.temp.cleanup()

    def _spawn_worker(self, cfg, *, env=None, stderr_path: Path | None = None):
        payload = dict(cfg)
        payload['module'] = str(QUEUE_MODULE_PATH)
        payload.setdefault('queue_dir', str(self.queue_dir))
        if stderr_path is not None:
            stderr_handle = open(stderr_path, 'w+', encoding='utf-8')
            self._handles.append(stderr_handle)
            stderr_target = stderr_handle
        else:
            stderr_target = subprocess.PIPE
        proc = subprocess.Popen(
            [sys.executable, '-I', '-c', _WORKER_SCRIPT, json.dumps(payload)],
            env=_clean_env() if env is None else env,
            stdout=subprocess.PIPE,
            stderr=stderr_target,
            text=True,
        )
        self._procs.append(proc)
        return proc

    def test_two_concurrent_processes_serialize_and_report_wait_details(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_a = self.base / 'a.result'
        result_b = self.base / 'b.result'
        err_b_path = self.base / 'b.stderr'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'suites': 'cards, goldens',
            'entered': str(entered_a),
            'release': str(release_a),
            'result': str(result_a),
        })
        self.assertTrue(_wait_for_path(entered_a), 'worker A never acquired the lock')

        proc_b = self._spawn_worker({
            'repo_root': str(self.wt_b),
            'suites': 'recipes',
            'result': str(result_b),
            'heartbeat_seconds': 0.12,
        }, stderr_path=err_b_path)
        self.assertTrue(_wait_for_text(err_b_path, 'waiting for local test queue'), 'worker B never logged wait notice')
        self.assertTrue(_wait_for_text(err_b_path, 'still waiting for local test queue'), 'worker B never logged heartbeat')
        self.assertFalse(result_b.exists(), 'worker B entered critical section while worker A held the lock')

        release_a.write_text('go', encoding='utf-8')
        _, err_a = proc_a.communicate(timeout=10)
        proc_b.communicate(timeout=10)
        err_b = err_b_path.read_text(encoding='utf-8')
        self.assertEqual(proc_a.returncode, 0, err_a)
        self.assertEqual(proc_b.returncode, 0, err_b)

        data_a = json.loads(result_a.read_text(encoding='utf-8'))
        data_b = json.loads(result_b.read_text(encoding='utf-8'))
        self.assertLessEqual(data_a['exit'], data_b['enter'], 'execution windows overlapped')
        self.assertFalse(data_a['waited'])
        self.assertTrue(data_b['waited'])

        self.assertEqual(err_a, '')
        self.assertIn('waiting for local test queue', err_b)
        self.assertIn(f'pid {data_a["pid"]}', err_b)
        self.assertIn('worktree wt-alpha', err_b)
        self.assertIn('suites: cards, goldens', err_b)
        self.assertIn('started ', err_b)
        self.assertIn('still waiting for local test queue', err_b)
        self.assertIn('acquired local test queue after', err_b)

    def test_fifo_order_preserved_across_multiple_waiters(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_a = self.base / 'a.result'
        result_b = self.base / 'b.result'
        result_c = self.base / 'c.result'
        err_b_path = self.base / 'b.stderr'
        err_c_path = self.base / 'c.stderr'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'entered': str(entered_a),
            'release': str(release_a),
            'result': str(result_a),
        })
        self.assertTrue(_wait_for_path(entered_a))

        proc_b = self._spawn_worker({
            'repo_root': str(self.wt_b),
            'hold_seconds': 0.15,
            'result': str(result_b),
        }, stderr_path=err_b_path)
        self.assertTrue(_wait_for_text(err_b_path, 'position 1;'))

        proc_c = self._spawn_worker({
            'repo_root': str(self.wt_c),
            'result': str(result_c),
        }, stderr_path=err_c_path)
        self.assertTrue(_wait_for_text(err_c_path, 'position 2;'))

        release_a.write_text('go', encoding='utf-8')
        for proc in (proc_a, proc_b, proc_c):
            _, err = proc.communicate(timeout=10)
            self.assertEqual(proc.returncode, 0, err)

        data_a = json.loads(result_a.read_text(encoding='utf-8'))
        data_b = json.loads(result_b.read_text(encoding='utf-8'))
        data_c = json.loads(result_c.read_text(encoding='utf-8'))
        self.assertLessEqual(data_a['exit'], data_b['enter'])
        self.assertLessEqual(data_b['exit'], data_c['enter'])

    def test_sigkilled_holder_releases_lock_immediately(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_b = self.base / 'b.result'
        err_b_path = self.base / 'b.stderr'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'entered': str(entered_a),
            'release': str(release_a),
        })
        self.assertTrue(_wait_for_path(entered_a))

        proc_b = self._spawn_worker({
            'repo_root': str(self.wt_b),
            'result': str(result_b),
        }, stderr_path=err_b_path)
        self.assertTrue(_wait_for_text(err_b_path, 'waiting for local test queue'))

        killed_at = time.monotonic()
        proc_a.kill()
        proc_a.wait(timeout=5)

        proc_b.communicate(timeout=5)
        elapsed = time.monotonic() - killed_at
        self.assertEqual(proc_b.returncode, 0, err_b_path.read_text(encoding='utf-8'))
        self.assertLess(elapsed, 3.0)
        self.assertTrue(result_b.is_file())

    def test_sigkilled_waiter_does_not_wedge_subsequent_waiters(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_a = self.base / 'a.result'
        result_c = self.base / 'c.result'
        err_b_path = self.base / 'b.stderr'
        err_c_path = self.base / 'c.stderr'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'entered': str(entered_a),
            'release': str(release_a),
            'result': str(result_a),
        })
        self.assertTrue(_wait_for_path(entered_a))

        proc_b = self._spawn_worker({'repo_root': str(self.wt_b)}, stderr_path=err_b_path)
        self.assertTrue(_wait_for_text(err_b_path, 'position 1;'))

        proc_c = self._spawn_worker({
            'repo_root': str(self.wt_c),
            'result': str(result_c),
        }, stderr_path=err_c_path)
        self.assertTrue(_wait_for_text(err_c_path, 'position 2;'))

        proc_b.kill()
        proc_b.wait(timeout=5)

        release_a.write_text('go', encoding='utf-8')
        _, err_a = proc_a.communicate(timeout=10)
        proc_c.communicate(timeout=5)
        self.assertEqual(proc_a.returncode, 0, err_a)
        self.assertEqual(proc_c.returncode, 0, err_c_path.read_text(encoding='utf-8'))
        self.assertTrue(result_c.is_file())
        remaining = [p for p in (self.queue_dir / 'tickets').iterdir() if p.name.endswith('.ticket')]
        self.assertEqual(remaining, [])

    def test_reentrant_nested_call_does_not_deadlock_and_stale_token_is_ignored(self):
        outer_result = self.base / 'outer.result'
        nested_result = self.base / 'nested.result'

        proc = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'result': str(outer_result),
            'nested_result': str(nested_result),
            'script': _WORKER_SCRIPT,
        })
        _, err = proc.communicate(timeout=10)
        self.assertEqual(proc.returncode, 0, err)
        outer = json.loads(outer_result.read_text(encoding='utf-8'))
        nested = json.loads(nested_result.read_text(encoding='utf-8'))
        self.assertFalse(outer['bypassed'])
        self.assertTrue(nested['bypassed'])
        self.assertTrue(nested['reentrant'])

        with local_queue.LocalTestQueue(self.wt_a, queue_dir=self.queue_dir, poll_interval=0.02) as q1:
            self.assertTrue(q1.acquired)
            with local_queue.LocalTestQueue(self.wt_a, queue_dir=self.queue_dir, poll_interval=0.02) as q2:
                self.assertTrue(q2.bypassed)
                self.assertTrue(q2.reentrant)

        stale_env = _clean_env({local_queue.TOKEN_ENV: outer['token']})
        (self.queue_dir / 'holder.json').write_text(
            json.dumps({'token': outer['token'], 'pid': 999999}), encoding='utf-8'
        )
        stale_result = self.base / 'stale.result'
        proc_stale = self._spawn_worker({
            'repo_root': str(self.wt_b),
            'result': str(stale_result),
        }, env=stale_env)
        _, err_stale = proc_stale.communicate(timeout=10)
        self.assertEqual(proc_stale.returncode, 0, err_stale)
        stale_data = json.loads(stale_result.read_text(encoding='utf-8'))
        self.assertFalse(stale_data['reentrant'])
        self.assertFalse(stale_data['bypassed'])

    def test_forced_sigkill_handoff_blocks_stale_descendant_from_bypassing_successor(self):
        """Even if a successor pauses between locking slot.lock and publishing holder.json,
        serialization under queue.lock prevents a dead holder's descendant from bypassing."""
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'entered': str(entered_a),
            'release': str(release_a),
        })
        self.assertTrue(_wait_for_path(entered_a))
        dead_token = json.loads(entered_a.read_text(encoding='utf-8'))['token']
        proc_a.kill()
        proc_a.wait(timeout=5)
        # Stale holder.json from SIGKILL'd A is still on disk with dead_token.
        self.assertEqual(local_queue.read_holder(self.queue_dir / 'holder.json')['token'], dead_token)

        paused_mid_handoff = threading.Event()
        allow_publish = threading.Event()
        original_write = local_queue.LocalTestQueue._write_holder_and_activate

        def delayed_publish(q_self):
            paused_mid_handoff.set()
            allow_publish.wait(timeout=5.0)
            return original_write(q_self)

        successor_acquired = threading.Event()
        release_successor = threading.Event()
        successor_errors = []

        def run_successor():
            try:
                with patch.object(local_queue.LocalTestQueue, '_write_holder_and_activate', delayed_publish):
                    with local_queue.LocalTestQueue(
                        self.wt_b,
                        suites_label='successor',
                        queue_dir=self.queue_dir,
                        env={},
                        stderr=io.StringIO(),
                        poll_interval=0.02,
                    ):
                        successor_acquired.set()
                        release_successor.wait(timeout=5.0)
            except BaseException as err:
                successor_errors.append(err)

        t = threading.Thread(target=run_successor)
        t.start()
        self.assertTrue(paused_mid_handoff.wait(timeout=5.0), 'successor never reached handoff window')

        # Spawn descendant carrying dead_token while successor holds slot.lock + queue.lock
        # and holder.json still shows dead_token.
        desc_result = self.base / 'desc.result'
        desc_err = self.base / 'desc.stderr'
        desc_proc = self._spawn_worker(
            {'repo_root': str(self.wt_c), 'result': str(desc_result)},
            env=_clean_env({local_queue.TOKEN_ENV: dead_token}),
            stderr_path=desc_err,
        )
        time.sleep(0.15)
        self.assertFalse(desc_result.exists(), 'stale descendant bypassed during handoff window')

        allow_publish.set()
        self.assertTrue(successor_acquired.wait(timeout=5.0))
        self.assertTrue(_wait_for_text(desc_err, 'waiting for local test queue'))
        self.assertFalse(desc_result.exists(), 'stale descendant must wait behind live successor')

        release_successor.set()
        t.join(timeout=5.0)
        self.assertEqual(successor_errors, [])
        desc_proc.communicate(timeout=10)
        self.assertEqual(desc_proc.returncode, 0, desc_err.read_text(encoding='utf-8'))
        desc_data = json.loads(desc_result.read_text(encoding='utf-8'))
        self.assertFalse(desc_data['reentrant'])
        self.assertTrue(desc_data['waited'])

    def test_same_instance_reentry_preserves_outer_slot_until_outer_exit(self):
        q = local_queue.LocalTestQueue(
            self.wt_a,
            suites_label='nested-same',
            queue_dir=self.queue_dir,
            env={},
            stderr=io.StringIO(),
            poll_interval=0.02,
        )
        with q:
            self.assertTrue(q.acquired)
            self.assertTrue(local_queue._is_slot_locked(self.queue_dir / 'slot.lock'))
            with q:
                self.assertTrue(q.acquired)
                self.assertTrue(local_queue._is_slot_locked(self.queue_dir / 'slot.lock'))
            # Inner exit must NOT release the slot held by the outer block.
            self.assertTrue(q.acquired)
            self.assertIsNotNone(q._slot_fd)
            self.assertTrue(local_queue._is_slot_locked(self.queue_dir / 'slot.lock'))
        # Outer exit releases the slot cleanly.
        self.assertFalse(q.acquired)
        self.assertIsNone(q._slot_fd)
        self.assertFalse(local_queue._is_slot_locked(self.queue_dir / 'slot.lock'))

    def test_interrupted_release_still_closes_slot_and_restores_token(self):
        prev_env = os.environ.get(local_queue.TOKEN_ENV)
        q = local_queue.LocalTestQueue(
            self.wt_a,
            suites_label='interrupt-release',
            queue_dir=self.queue_dir,
            stderr=io.StringIO(),
            poll_interval=0.02,
        )
        q.acquire()
        token = q.token
        self.assertIsNotNone(token)
        self.assertEqual(os.environ.get(local_queue.TOKEN_ENV), token)

        with patch.object(local_queue, 'read_holder', side_effect=KeyboardInterrupt('injected')):
            with self.assertRaises(KeyboardInterrupt):
                q.release()

        self.assertIsNone(q._slot_fd)
        self.assertFalse(q.acquired)
        self.assertFalse(local_queue._is_slot_locked(self.queue_dir / 'slot.lock'))
        self.assertNotIn(token, local_queue._ACTIVE_TOKENS)
        self.assertEqual(os.environ.get(local_queue.TOKEN_ENV), prev_env)

    @unittest.skipIf(os.name == 'nt', 'chmod 000 permission check is POSIX-specific')
    def test_unreadable_stale_ticket_fails_explicitly_instead_of_hanging(self):
        tickets_dir = self.queue_dir / 'tickets'
        tickets_dir.mkdir(parents=True, exist_ok=True)
        bad_ticket = tickets_dir / '00000000000000000001-00000001-deadbeef.ticket'
        bad_ticket.write_bytes(b'')
        os.chmod(bad_ticket, 0o000)
        try:
            if os.geteuid() == 0:
                self.skipTest('root ignores chmod 000')
            with self.assertRaises(local_queue.QueueError) as ctx:
                with local_queue.LocalTestQueue(
                    self.wt_a,
                    queue_dir=self.queue_dir,
                    env={},
                    stderr=io.StringIO(),
                    poll_interval=0.02,
                ):
                    pass
            msg = str(ctx.exception)
            self.assertIn(str(bad_ticket.name), msg)
            self.assertIn('--no-queue', msg)
        finally:
            os.chmod(bad_ticket, 0o600)

    def test_spawned_child_process_does_not_inherit_lock_fd(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_b = self.base / 'b.result'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'entered': str(entered_a),
            'release': str(release_a),
            'spawn_stray_seconds': 15.0,
        })
        self.assertTrue(_wait_for_path(entered_a))
        data_a = json.loads(entered_a.read_text(encoding='utf-8'))
        stray_pid = data_a['child_pid']
        self.assertIsNotNone(stray_pid)
        self.assertFalse(data_a['slot_inheritable'], 'slot lock FD must be non-inheritable')

        # SIGKILL the holder without running release() (no LOCK_UN): child was spawned with
        # close_fds=False, so only O_CLOEXEC / non-inheritable flags stop it holding slot.lock.
        proc_a.kill()
        proc_a.wait(timeout=5)

        try:
            if os.name != 'nt':
                os.kill(stray_pid, 0)
            started = time.monotonic()
            proc_b = self._spawn_worker({
                'repo_root': str(self.wt_b),
                'result': str(result_b),
            })
            _, err_b = proc_b.communicate(timeout=5)
            elapsed = time.monotonic() - started
            self.assertEqual(proc_b.returncode, 0, err_b)
            self.assertLess(elapsed, 3.0, 'stray child inherited lock FD and blocked worker B')
            data_b = json.loads(result_b.read_text(encoding='utf-8'))
            self.assertFalse(data_b['waited'])
        finally:
            try:
                os.kill(stray_pid, signal.SIGTERM)
            except OSError:
                pass

    @unittest.skipIf(os.name == 'nt', 'POSIX SIGINT/SIGTERM delivery')
    def test_sigint_and_sigterm_while_waiting_exit_cleanly_and_preserve_holder(self):
        entered_a = self.base / 'a.entered'
        release_a = self.base / 'a.release'
        result_a = self.base / 'a.result'

        proc_a = self._spawn_worker({
            'repo_root': str(self.wt_a),
            'suites': 'holder-suite',
            'entered': str(entered_a),
            'release': str(release_a),
            'result': str(result_a),
        })
        self.assertTrue(_wait_for_path(entered_a))
        holder_before = json.loads((self.queue_dir / 'holder.json').read_text(encoding='utf-8'))

        for sig, expected_code in ((signal.SIGINT, 130), (signal.SIGTERM, 143)):
            waiter_err = self.base / f'waiter-{sig.name}.stderr'
            waiter = self._spawn_worker(
                {'repo_root': str(self.wt_b), 'suites': f'waiter-{sig.name}'},
                stderr_path=waiter_err,
            )
            self.assertTrue(_wait_for_text(waiter_err, 'waiting for local test queue'))
            waiter.send_signal(sig)
            waiter.communicate(timeout=5)
            self.assertEqual(waiter.returncode, expected_code, f'{sig.name} exit code mismatch')
            tickets = [p for p in (self.queue_dir / 'tickets').iterdir() if p.name.endswith('.ticket')]
            self.assertEqual(tickets, [], f'leftover ticket after {sig.name}')
            holder_after = json.loads((self.queue_dir / 'holder.json').read_text(encoding='utf-8'))
            self.assertEqual(holder_after, holder_before)

        release_a.write_text('go', encoding='utf-8')
        _, err_a = proc_a.communicate(timeout=10)
        self.assertEqual(proc_a.returncode, 0, err_a)


class RunPyQueueIntegrationTests(unittest.TestCase):
    def test_list_does_not_touch_queue_dir(self):
        with tempfile.TemporaryDirectory() as tmp:
            queue_base = Path(tmp) / 'never-created'
            env = _clean_env({local_queue.QUEUE_DIR_ENV: str(queue_base)})
            proc = subprocess.run(
                [sys.executable, str(RUN_PY_PATH), '--list'],
                cwd=ROOT,
                env=env,
                capture_output=True,
                text=True,
                timeout=10,
            )
            self.assertEqual(proc.returncode, 0, proc.stderr)
            self.assertIn('run-tool', proc.stdout)
            self.assertFalse(queue_base.exists(), '--list should not create or touch the queue directory')

    def test_parallel_interruption_cancels_pending_suites_and_reaps_active_subprocesses(self):
        fake_suites = [
            suite_runner.Suite(f's{i}', 'python', f'fake suite {i}', folder='tests/facts-drift')
            for i in range(6)
        ]
        started = []
        started_lock = threading.Lock()
        two_started = threading.Event()
        release_active = threading.Event()

        def fake_run(self_runner, suite):
            with started_lock:
                started.append(suite.name)
                if len(started) >= 2:
                    two_started.set()
            release_active.wait(timeout=5.0)
            return True, 0.0, self_runner.logs / f'{suite.name}.log'

        def interrupting_as_completed(futures):
            two_started.wait(timeout=5.0)
            raise local_queue.QueueInterrupted(getattr(signal, 'SIGTERM', 15))

        orig_cancel = suite_runner.Runner.cancel

        def fake_cancel(self_runner):
            orig_cancel(self_runner)
            release_active.set()

        with patch.object(suite_runner, 'SUITES', fake_suites), \
             patch.object(suite_runner, 'BY_NAME', {s.name: s for s in fake_suites}), \
             patch.object(suite_runner.Runner, 'run', fake_run), \
             patch.object(suite_runner.Runner, 'cancel', fake_cancel), \
             patch.object(suite_runner, 'as_completed', interrupting_as_completed), \
             patch.object(suite_runner, 'say'):
            rc = suite_runner.main(['--no-queue', '--jobs', '2'])
        self.assertEqual(rc, 128 + getattr(signal, 'SIGTERM', 15))
        self.assertEqual(len(started), 2, f'pending suites started after interruption: {started}')

        # Also verify Runner.cancel() terminates and reaps active child subprocesses cleanly.
        with tempfile.TemporaryDirectory() as tmp:
            runner = suite_runner.Runner(None, tmp, False, False)
            log = runner.logs / 'sleep.log'
            step_done = threading.Event()
            step_result = []

            def run_sleeper():
                step_result.append(
                    runner.step(log, [sys.executable, '-I', '-c', 'import time; time.sleep(30)'], 'run')
                )
                step_done.set()

            worker = threading.Thread(target=run_sleeper)
            worker.start()
            deadline = time.monotonic() + 5.0
            while time.monotonic() < deadline:
                with runner._proc_lock:
                    if runner._active_procs:
                        break
                time.sleep(0.02)
            with runner._proc_lock:
                self.assertEqual(len(runner._active_procs), 1)
                active_proc = next(iter(runner._active_procs))
            runner.cancel()
            self.assertTrue(step_done.wait(timeout=5.0))
            worker.join(timeout=5.0)
            self.assertIsNotNone(active_proc.poll(), 'active subprocess was not reaped by Runner.cancel()')
            self.assertEqual(step_result, [False])

    @unittest.skipIf(os.name == 'nt', 'POSIX SIGTERM delivery')
    def test_sigterm_immediately_after_spawn_reaps_child_before_slot_release(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp)
            queue_dir = base / 'queue'
            runner = suite_runner.Runner(None, base / 'artifacts', False, False)
            log = runner.logs / 'spawn-race.log'
            spawned: list[subprocess.Popen] = []
            reaped_before_release: list[bool] = []
            orig_popen = suite_runner.subprocess.Popen
            orig_release = local_queue.LocalTestQueue.release

            def popen_with_immediate_sigterm(*args, **kwargs):
                proc = orig_popen(*args, **kwargs)
                spawned.append(proc)
                os.kill(os.getpid(), signal.SIGTERM)
                return proc

            def spy_release(q_self):
                if spawned:
                    reaped_before_release.append(spawned[0].poll() is not None)
                return orig_release(q_self)

            try:
                with patch.object(suite_runner.subprocess, 'Popen', popen_with_immediate_sigterm), \
                     patch.object(local_queue.LocalTestQueue, 'release', spy_release):
                    with self.assertRaises(local_queue.QueueInterrupted) as ctx:
                        with local_queue.LocalTestQueue(
                            ROOT,
                            suites_label='spawn-race',
                            queue_dir=queue_dir,
                            env={},
                            stderr=io.StringIO(),
                            poll_interval=0.02,
                        ):
                            runner.step(log, [sys.executable, '-I', '-c', 'import time; time.sleep(30)'], 'run')
                self.assertEqual(ctx.exception.signum, signal.SIGTERM)
                self.assertEqual(len(spawned), 1)
                self.assertEqual(reaped_before_release, [True], 'child was still alive when queue slot released')
                self.assertEqual(runner._active_procs, set())
                self.assertFalse(local_queue._is_slot_locked(queue_dir / 'slot.lock'))
            finally:
                for proc in spawned:
                    if proc.poll() is None:
                        proc.kill()
                        proc.wait(timeout=5)

    def test_bypasses_and_contention_end_to_end(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp)
            queue_base = base / 'queue-base'
            env = _clean_env({local_queue.QUEUE_DIR_ENV: str(queue_base)})
            holder_err = io.StringIO()
            with local_queue.LocalTestQueue(ROOT, suites_label='held-by-test', env=env, stderr=holder_err) as holder:
                self.assertTrue(holder.acquired)

                # 1. --no-queue bypasses while slot is held.
                res_no_queue = subprocess.run(
                    [sys.executable, str(RUN_PY_PATH), '--no-queue', '--suite', 'facts-drift'],
                    cwd=ROOT,
                    env=env,
                    capture_output=True,
                    text=True,
                    timeout=15,
                )
                self.assertEqual(res_no_queue.returncode, 0, res_no_queue.stderr + res_no_queue.stdout)
                self.assertNotIn('waiting for local test queue', res_no_queue.stderr)

                # 2. SOLOSTONE_NO_TEST_QUEUE=1 bypasses while slot is held.
                env_disabled = dict(env, **{local_queue.NO_QUEUE_ENV: '1'})
                res_env = subprocess.run(
                    [sys.executable, str(RUN_PY_PATH), '--suite', 'facts-drift'],
                    cwd=ROOT,
                    env=env_disabled,
                    capture_output=True,
                    text=True,
                    timeout=15,
                )
                self.assertEqual(res_env.returncode, 0, res_env.stderr + res_env.stdout)
                self.assertNotIn('waiting for local test queue', res_env.stderr)

                # 3. --ci bypasses while slot is held.
                res_ci = subprocess.run(
                    [sys.executable, str(RUN_PY_PATH), '--ci', '--suite', 'facts-drift'],
                    cwd=ROOT,
                    env=env,
                    capture_output=True,
                    text=True,
                    timeout=15,
                )
                self.assertEqual(res_ci.returncode, 0, res_ci.stderr + res_ci.stdout)
                self.assertNotIn('waiting for local test queue', res_ci.stderr)

                # 4. Nested/re-entrant run carrying the active holder token does not deadlock.
                env_reentrant = dict(env, **{local_queue.TOKEN_ENV: holder.token})
                res_nested = subprocess.run(
                    [sys.executable, str(RUN_PY_PATH), '--suite', 'facts-drift'],
                    cwd=ROOT,
                    env=env_reentrant,
                    capture_output=True,
                    text=True,
                    timeout=15,
                )
                self.assertEqual(res_nested.returncode, 0, res_nested.stderr + res_nested.stdout)
                self.assertNotIn('waiting for local test queue', res_nested.stderr)

                # 5. Normal queued run logs wait notice with holder identity, then passes after release.
                queued_err = base / 'queued.stderr'
                with open(queued_err, 'w+', encoding='utf-8') as err_handle:
                    queued = subprocess.Popen(
                        [sys.executable, str(RUN_PY_PATH), '--suite', 'facts-drift'],
                        cwd=ROOT,
                        env=env,
                        stdout=subprocess.PIPE,
                        stderr=err_handle,
                        text=True,
                    )
                    try:
                        self.assertTrue(_wait_for_text(queued_err, 'suites: held-by-test'))
                        self.assertIsNone(queued.poll(), 'queued run.py should still be waiting')
                    finally:
                        holder.release()
                    out, _ = queued.communicate(timeout=15)
                err = queued_err.read_text(encoding='utf-8')
                self.assertEqual(queued.returncode, 0, err + out)
                self.assertIn('waiting for local test queue', err)
                self.assertIn('suites: held-by-test', err)
                self.assertIn('acquired local test queue after', err)


if __name__ == '__main__':
    unittest.main()
