"""Tests for the coverage gate (scripts/coverage-gate.py).

Run: python3 -m unittest discover -s scripts -p "test_*.py"
"""
import pathlib
import subprocess
import sys
import tempfile
import unittest
from xml.sax.saxutils import quoteattr

GATE = pathlib.Path(__file__).resolve().parent / "coverage-gate.py"


def report(classes):
    """A minimal Cobertura report; classes = [(filename, [(line, hits, condition-coverage or None), ...]), ...]."""
    body = []
    for filename, lines in classes:
        rows = "".join(
            f'<line number="{n}" hits="{h}"' + (f' branch="True" condition-coverage="{c}"' if c else "") + " />"
            for n, h, c in lines)
        body.append(f"<class filename={quoteattr(filename)}><lines>{rows}</lines></class>")
    return f"<coverage><packages><package><classes>{''.join(body)}</classes></package></packages></coverage>"


class CoverageGateTests(unittest.TestCase):
    def gate(self, *reports, expected=None, extra=()):
        with tempfile.TemporaryDirectory() as results:
            for i, xml in enumerate(reports):
                folder = pathlib.Path(results) / f"run{i}"
                folder.mkdir()
                (folder / "coverage.cobertura.xml").write_text(xml)
            command = [sys.executable, str(GATE), results, *extra]
            if expected is not None:
                command += ["--expected-reports", str(expected)]
            return subprocess.run(command, text=True, capture_output=True)

    ONE = report([("GeneratorClient.cs", [(1, 1, None), (2, 1, "100% (2/2)")])])

    def test_FullCoverage_Passes(self):
        result = self.gate(self.ONE)

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("line coverage   100.00%", result.stdout)
        self.assertIn("branch coverage 100.00%", result.stdout)

    def test_BelowLineThreshold_Fails(self):
        result = self.gate(report([("GeneratorClient.cs", [(1, 1, None), (2, 0, None)])]))

        self.assertNotEqual(0, result.returncode)
        self.assertIn("line coverage    50.00%", result.stdout)
        self.assertIn("below threshold", result.stderr)

    def test_BelowBranchThreshold_Fails(self):
        result = self.gate(report([("GeneratorClient.cs", [(1, 1, "50% (1/2)")])]))

        self.assertNotEqual(0, result.returncode)
        self.assertIn("branch coverage  50.00%", result.stdout)

    def test_SameLineInTwoReports_CountsOnceWithTheBestHits(self):
        result = self.gate(
            report([("GeneratorClient.cs", [(1, 0, None), (2, 1, "50% (1/2)")])]),
            report([("GeneratorClient.cs", [(1, 3, None), (2, 1, "100% (2/2)")])]),
            expected=2)

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("line coverage   100.00%", result.stdout)
        self.assertIn("branch coverage 100.00%", result.stdout)

    def test_TestSources_AreIgnored(self):
        result = self.gate(report([
            ("GeneratorClient.cs", [(1, 1, None)]),
            ("tests/TabTabGo.Services.Generator.Tests/GeneratorClientTests.cs", [(1, 0, None)]),
        ]))

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_FewerReportsThanExpected_FailsClosed(self):
        result = self.gate(expected=1)

        self.assertNotEqual(0, result.returncode)
        self.assertIn("found 0 coverage report(s), expected 1", result.stderr)

    def test_MoreReportsThanExpected_FailsClosed(self):
        result = self.gate(self.ONE, self.ONE)

        self.assertNotEqual(0, result.returncode)
        self.assertIn("found 2 coverage report(s), expected 1", result.stderr)

    def test_ReportWithoutLines_FailsClosed(self):
        result = self.gate(report([("GeneratorClient.cs", [])]))

        self.assertNotEqual(0, result.returncode)
        self.assertIn("no coverage data", result.stderr)

    def test_ThresholdsCanBeRaised(self):
        result = self.gate(report([("GeneratorClient.cs", [(1, 1, None), (2, 0, None)])]), extra=("--line", "40"))

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
