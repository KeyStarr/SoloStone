"""Tests for optional .NET coverage in tests/run.py."""
from concurrent.futures import ThreadPoolExecutor
import importlib.util
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


spec = importlib.util.spec_from_file_location('suite_runner_coverage', Path(__file__).resolve().parents[1] / 'run.py')
suite_runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(suite_runner)


class RunnerCoverageTests(unittest.TestCase):
    def test_parse_coverage_directory(self):
        self.assertIsNone(suite_runner.parse([]).coverage)
        self.assertEqual(suite_runner.parse(['--coverage', 'reports']).coverage, Path('reports'))

    def test_coverage_command_disabled(self):
        with tempfile.TemporaryDirectory() as folder:
            runner = suite_runner.Runner('dotnet', folder, True, False)
            command = ['dotnet', 'suite.dll', '--synthetic']
            self.assertIs(runner._coverage_command(command, 'suite'), command)

    def test_coverage_command_enabled(self):
        with tempfile.TemporaryDirectory() as folder:
            coverage = Path(folder).resolve() / 'reports'
            runner = suite_runner.Runner('dotnet', folder, True, False, coverage=coverage)
            command = ['dotnet', 'suite.dll', '--synthetic']
            self.assertEqual(runner._coverage_command(command, 'suite'), [
                'dotnet', 'tool', 'run', 'dotnet-coverage', '--', 'collect', '--nologo', '-f', 'cobertura',
                '-o', str(coverage / 'suite.cobertura.xml'), '--', *command,
            ])
            self.assertTrue(coverage.is_dir())

    def test_ensure_instrumented_deduplicates_shared_dll(self):
        with tempfile.TemporaryDirectory() as folder:
            runner = suite_runner.Runner('dotnet', folder, True, False, coverage=Path(folder) / 'reports')
            log = runner.logs / 'coverage.log'
            program = runner.hssim_dll()
            with patch.object(runner, 'step', return_value=True) as step:
                with ThreadPoolExecutor(max_workers=2) as pool:
                    first = pool.submit(runner._ensure_instrumented, log, program)
                    second = pool.submit(runner._ensure_instrumented, log, program)
                    self.assertTrue(first.result())
                    self.assertTrue(second.result())
            step.assert_called_once_with(log, [
                'dotnet', 'tool', 'run', 'dotnet-coverage', '--', 'instrument', str(program),
            ], 'instrument')

    def test_failed_instrumentation_is_not_repeated(self):
        with tempfile.TemporaryDirectory() as folder:
            runner = suite_runner.Runner('dotnet', folder, True, False, coverage=Path(folder) / 'reports')
            log = runner.logs / 'coverage.log'
            with patch.object(runner, 'step', return_value=False) as step:
                self.assertFalse(runner._ensure_instrumented(log, runner.hssim_dll()))
                self.assertFalse(runner._ensure_instrumented(log, runner.hssim_dll()))
            step.assert_called_once()
