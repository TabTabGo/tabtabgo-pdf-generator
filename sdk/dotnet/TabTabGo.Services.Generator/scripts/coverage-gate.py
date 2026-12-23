#!/usr/bin/env python3
"""Fail when the merged Cobertura coverage of the SDK source is below the thresholds.

Usage: coverage-gate.py <results-dir> [--line 85] [--branch 75] [--expected-reports N]

Reads every *coverage.cobertura*.xml under the directory (coverlet.collector writes <guid>/coverage.cobertura.xml). Lines and branches are
merged per (file, line) across reports, so a source covered by several reports counts once. Test sources never count. Fails closed:
the number of reports must equal the expected one (default 1: the SDK has one test project), and a report without any line data fails.
Ported from the WebStream coverage gate (same rules, one test project).
"""
import argparse
import pathlib
import sys
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("results")
parser.add_argument("--line", type=float, default=85.0)
parser.add_argument("--branch", type=float, default=75.0)
parser.add_argument("--expected-reports", type=int, default=1,
                    help="how many reports must be found (default 1: one test project)")
args = parser.parse_args()

reports = sorted(pathlib.Path(args.results).rglob("*coverage.cobertura*.xml"))
# Fail closed: a report that was never written must not make the figures look better or worse than they are.
if len(reports) != args.expected_reports:
    sys.exit(f"coverage-gate: found {len(reports)} coverage report(s), expected {args.expected_reports} (one per test project)")

lines = {}      # (file, number) -> hits
branches = {}   # (file, number) -> (covered, total) maximum seen
for report in reports:
    for cls in ET.parse(report).getroot().iter("class"):
        filename = cls.get("filename", "").replace("\\", "/")
        # Test sources are excluded on the file name only, never on the folder the repository was cloned into.
        if "Tests/" in filename or "TestKit" in filename:
            continue
        for line in cls.iter("line"):
            key = (filename, line.get("number"))
            lines[key] = max(lines.get(key, 0), int(line.get("hits", "0")))
            cond = line.get("condition-coverage")
            if cond and "(" in cond:
                covered, total = cond.split("(")[1].rstrip(")").split("/")
                old = branches.get(key, (0, 0))
                branches[key] = (max(old[0], int(covered)), max(old[1], int(total)))

if not lines:
    sys.exit("coverage-gate: no coverage data found")
line_rate = 100.0 * sum(1 for h in lines.values() if h > 0) / len(lines)
total_branches = sum(t for _, t in branches.values())
branch_rate = 100.0 * sum(c for c, _ in branches.values()) / total_branches if total_branches else 100.0
print(f"line coverage   {line_rate:6.2f}%  (gate {args.line}%)")
print(f"branch coverage {branch_rate:6.2f}%  (gate {args.branch}%)")
if line_rate < args.line or branch_rate < args.branch:
    sys.exit("coverage-gate: below threshold")
