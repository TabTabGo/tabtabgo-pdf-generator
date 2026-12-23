"""Tests for scripts/release_verify.py and for the guarantees of .github/workflows/sdk-release.yml and sdk-ci.yml.

Run: python3 -m unittest discover -s scripts -p "test_*.py"
"""
import hashlib
import json
import pathlib
import os
import re
import subprocess
import sys
import tempfile
import unittest

SCRIPTS = pathlib.Path(__file__).resolve().parent
SDK_ROOT = SCRIPTS.parent                # sdk/dotnet/TabTabGo.Services.Generator
REPO = SCRIPTS.parents[3]                # the repository root
WORKFLOWS = REPO / ".github" / "workflows"
P = "sdk-dotnet-v"


def code(text: str) -> str:
    """A workflow without its full-line comments (a comment may mention what the workflow must not do)."""
    return "\n".join(line for line in text.splitlines() if not line.lstrip().startswith("#"))
sys.path.insert(0, str(SCRIPTS))
import release_verify as rv  # noqa: E402


def branches(*names: str) -> str:
    return "\n".join(f"  origin/{n}" for n in names)


def make_repo(root: pathlib.Path, tfm="net10.0", version="10.0.0", props_version=True, csproj_version=None, extra=""):
    """A minimal tree: Directory.Build.props, one packable and one non-packable project."""
    pv = f"<Version>{version}</Version>" if props_version else ""
    (root / "Directory.Build.props").write_text(
        f"<Project><PropertyGroup><TargetFramework>{tfm}</TargetFramework>{pv}"
        f"<PackageValidationBaselineVersion>8.0.1</PackageValidationBaselineVersion></PropertyGroup></Project>")
    lib = root / "src" / "Lib"
    lib.mkdir(parents=True)
    cv = f"<Version>{csproj_version}</Version>" if csproj_version else ""
    (lib / "Lib.csproj").write_text(f"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup>{cv}{extra}</PropertyGroup></Project>")
    empty = root / "src" / "Empty"
    empty.mkdir(parents=True)
    (empty / "Empty.csproj").write_text("<Project><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>")


class TagTests(unittest.TestCase):
    CASES = [
        (P + "8.0.1", "net8.0", "8.0.1", "releases/v8.0.x/v8.0.1"),
        (P + "10.0.0", "net10.0", "10.0.0", "releases/v10.0.x/v10.0.0"),
        (P + "11.0.0", "net11.0", "11.0.0", "releases/v11.0.x/v11.0.0"),
    ]

    def check(self, tag, tfm, version, branch, **kw):
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            make_repo(root, tfm, version, **kw)
            return rv.check_tag(tag, root, branches("master", branch))

    def test_valid_tags_pass(self):
        for tag, tfm, version, branch in self.CASES:
            with self.subTest(tag=tag):
                self.assertEqual(tag[len(P):], self.check(tag, tfm, version, branch).version)

    def test_v8_style_version_in_each_csproj_passes(self):
        self.assertEqual("8.0.1", self.check(P + "8.0.1", "net8.0", "8.0.1", "releases/v8.0.x/v8.0.1",
                                              props_version=False, csproj_version="8.0.1").version)

    def test_project_without_any_version_is_refused(self):
        with self.assertRaises(rv.ReleaseError):
            self.check(P + "8.0.1", "net8.0", "8.0.1", "releases/v8.0.x/v8.0.1", props_version=False)

    def test_version_mismatch_is_refused(self):
        with self.assertRaises(rv.ReleaseError):
            self.check(P + "10.0.1", "net10.0", "10.0.0", "releases/v10.0.x/v10.0.1")
        with self.assertRaises(rv.ReleaseError):  # a csproj overriding the shared version
            self.check(P + "10.0.0", "net10.0", "10.0.0", "releases/v10.0.x/v10.0.0", csproj_version="10.0.1")

    def test_wrong_major_is_refused(self):
        with self.assertRaises(rv.ReleaseError):
            self.check(P + "10.0.0", "net8.0", "10.0.0", "releases/v10.0.x/v10.0.0")
        with self.assertRaises(rv.ReleaseError):
            self.check(P + "11.0.0", "net10.0", "11.0.0", "releases/v11.0.x/v11.0.0")

    def test_commit_must_be_on_the_matching_release_branch(self):
        for bad in ("releases/v10.0.x/v10.0.0", "releases/v11.1.x/v11.1.0", "features/x", "master"):
            with self.subTest(branch=bad), tempfile.TemporaryDirectory() as d:
                root = pathlib.Path(d)
                make_repo(root, "net11.0", "11.0.0")
                with self.assertRaises(rv.ReleaseError):
                    rv.check_tag(P + "11.0.0", root, branches(bad))

    def test_unstable_and_malformed_tags_are_refused(self):
        for tag in (P + "11.0.0-rc.1", P + "11.0.0+meta", P + "11.0.0-local", P + "011.0.0", P + "11.00.0", P + "11.0", P + "11.0.0\n",
                    P + "１１.0.0", P + "x", "v8.0" + ".0", "v11.0" + ".0", "11.0.0", "sdk-v8.0.0", "SDK-DOTNET-V8.0.0", " " + P + "8.0.0"):
            with self.subTest(tag=tag), self.assertRaises(rv.ReleaseError):
                rv.parse_tag(tag)

    def test_stable_only_message_for_prerelease(self):
        with self.assertRaises(rv.ReleaseError) as ctx:
            rv.parse_tag(P + "11.0.0-rc.1")
        self.assertIn("stable", str(ctx.exception))

    def test_bare_service_style_tag_is_refused(self):
        # the repository also holds a service: a bare v8.0.0 would read as a release of it
        with self.assertRaises(rv.ReleaseError):
            rv.parse_tag("v8.0" + ".0")
        self.assertEqual("sdk-dotnet-v", rv.TAG_PREFIX)

    def test_cli_prints_version_output_and_fails_with_exit_code_1(self):
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            make_repo(root)
            self.assertEqual(0, rv.main(["tag", P + "10.0.0", "--root", d, "--branches", branches("releases/v10.0.x/v10.0.0")]))
            self.assertEqual(1, rv.main(["tag", P + "10.0.0-rc.1", "--root", d, "--branches", branches("releases/v10.0.x/v10.0.0")]))


class VersionTests(unittest.TestCase):
    def test_prints_the_common_version_and_refuses_differences(self):
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            make_repo(root, version="10.0.0")
            self.assertEqual("10.0.0", rv.declared_version(root))
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            make_repo(root, props_version=False, csproj_version="8.0.1")
            other = root / "src" / "Other"
            other.mkdir()
            (other / "Other.csproj").write_text("<Project><PropertyGroup><Version>8.0.2</Version></PropertyGroup></Project>")
            with self.assertRaises(rv.ReleaseError):
                rv.declared_version(root)


class DependencyTests(unittest.TestCase):
    def test_prerelease_floating_and_local_versions_are_refused(self):
        for version in ("1.0.0-beta.1", "1.*", "[1.0.0, 2.0.0)-rc", "1.0.0-local"):
            with self.subTest(version=version), tempfile.TemporaryDirectory() as d:
                root = pathlib.Path(d)
                make_repo(root)
                (root / "Directory.Packages.props").write_text(f'<Project><ItemGroup><PackageVersion Include="X" Version="{version}" /></ItemGroup></Project>')
                with self.assertRaises(rv.ReleaseError):
                    rv.check_tag(P + "10.0.0", root, branches("releases/v10.0.x/v10.0.0"))

    def test_stable_ranges_and_property_references_pass(self):
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            make_repo(root)
            (root / "Directory.Packages.props").write_text(
                '<Project><ItemGroup><PackageVersion Include="X" Version="13.0.4" /><PackageReference Include="Y" Version="$(V)" />'
                '</ItemGroup></Project>')
            rv.check_tag(P + "10.0.0", root, branches("releases/v10.0.x/v10.0.0"))


class AuditTests(unittest.TestCase):
    CLEAN = "The given project `A` has no vulnerable packages given the current sources.\n"

    def test_clean_passes(self):
        rv.check_audit(self.CLEAN, "vulnerable")

    def test_findings_fail(self):
        with self.assertRaises(rv.ReleaseError):
            rv.check_audit("Project `A` has the following vulnerable packages\n   > X 1.0 High\n", "vulnerable")

    def test_findings_of_ignored_test_projects_are_dropped_but_others_still_fail(self):
        text = (self.CLEAN + "Project `X.Test` has the following deprecated packages\n   [net8.0]:\n   > xunit 2.9.3 Legacy\n\n"
                "The given project `Lib` has no deprecated packages given the current sources.\n")
        rv.check_audit(text, "deprecated", r"\.Tests?$")
        with self.assertRaises(rv.ReleaseError):
            rv.check_audit(text, "deprecated")
        with self.assertRaises(rv.ReleaseError):
            rv.check_audit(text.replace("X.Test", "Lib2"), "deprecated", r"\.Tests?$")

    def test_unreadable_source_fails_closed(self):
        for text in (self.CLEAN + "warning NU1900: Error occurred while getting package vulnerability data", "", "garbage"):
            with self.subTest(text=text), self.assertRaises(rv.ReleaseError):
                rv.check_audit(text, "vulnerable")


class NotPublishedTests(unittest.TestCase):
    def test_not_found_passes(self):
        rv.check_not_published(["TabTabGo.Core"], "10.0.0", status=lambda url: 404)

    def test_exists_fails(self):
        with self.assertRaises(rv.ReleaseError):
            rv.check_not_published(["TabTabGo.Core"], "10.0.0", status=lambda url: 200)

    def test_unknown_answer_and_network_error_fail(self):
        with self.assertRaises(rv.ReleaseError):
            rv.check_not_published(["TabTabGo.Core"], "10.0.0", status=lambda url: 503)

        def boom(url):
            raise OSError("down")
        with self.assertRaises(rv.ReleaseError):
            rv.check_not_published(["TabTabGo.Core"], "10.0.0", status=boom)


class BaselineTests(unittest.TestCase):
    def setup(self, d, pins):
        root = pathlib.Path(d)
        make_repo(root, extra="<PackageId>TabTabGo.Lib</PackageId>")
        (root / "scripts").mkdir()
        (root / "scripts" / "baseline.json").write_text(json.dumps({"version": "8.0.1", "sha256": pins}))
        cache = root / "cache" / "tabtabgo.lib" / "8.0.1"
        cache.mkdir(parents=True)
        payload = b"nupkg"
        (cache / "tabtabgo.lib.8.0.1.nupkg").write_bytes(payload)
        return root, hashlib.sha256(payload).hexdigest()

    def run_check(self, root):
        rv.check_baseline(root, root / "scripts" / "baseline.json", root / "cache")

    def test_empty_pins_fail_closed(self):
        with tempfile.TemporaryDirectory() as d:
            root, _ = self.setup(d, {})
            with self.assertRaises(rv.ReleaseError):
                self.run_check(root)

    def test_matching_pin_passes_and_wrong_pin_fails(self):
        with tempfile.TemporaryDirectory() as d:
            root, digest = self.setup(d, {})
            (root / "scripts" / "baseline.json").write_text(json.dumps({"version": "8.0.1", "sha256": {"TabTabGo.Lib": digest}}))
            self.run_check(root)
            (root / "scripts" / "baseline.json").write_text(json.dumps({"version": "8.0.1", "sha256": {"TabTabGo.Lib": "0" * 64}}))
            with self.assertRaises(rv.ReleaseError):
                self.run_check(root)

    def test_provisional_pins_are_refused_even_when_they_match(self):
        with tempfile.TemporaryDirectory() as d:
            root, digest = self.setup(d, {})
            config = root / "scripts" / "baseline.json"
            config.write_text(json.dumps({"version": "8.0.1", "provisional": True, "sha256": {"TabTabGo.Lib": digest}}))
            with self.assertRaisesRegex(rv.ReleaseError, "provisional"):
                self.run_check(root)
            config.write_text(json.dumps({"version": "8.0.1", "sha256": {"TabTabGo.Lib": digest}}))
            self.run_check(root)

    def test_props_baseline_must_equal_the_pinned_version(self):
        with tempfile.TemporaryDirectory() as d:
            root, digest = self.setup(d, {})
            (root / "scripts" / "baseline.json").write_text(json.dumps({"version": "8.0.1", "sha256": {"TabTabGo.Lib": digest}}))
            props = root / "Directory.Build.props"
            props.write_text(props.read_text().replace("8.0.1</Package", "8.0.1-alpha-01</Package"))
            with self.assertRaises(rv.ReleaseError):
                self.run_check(root)

    def test_prerelease_baseline_version_is_refused(self):
        with tempfile.TemporaryDirectory() as d:
            root, _ = self.setup(d, {})
            (root / "scripts" / "baseline.json").write_text(json.dumps({"version": "8.0.1-alpha-01", "sha256": {}}))
            with self.assertRaises(rv.ReleaseError):
                self.run_check(root)


class WorkflowTests(unittest.TestCase):
    """Static guarantees of the SDK workflows: they must not be weakened by an edit."""

    def setUp(self):
        self.text = code((WORKFLOWS / "sdk-release.yml").read_text())
        self.ci = code((WORKFLOWS / "sdk-ci.yml").read_text())

    def test_legacy_workflow_is_gone(self):
        self.assertFalse((WORKFLOWS / "sdk-nuget-publish.yml").exists())

    def test_no_sdk_workflow_reads_a_secret(self):
        # the repository's secrets belong to the PDF generator service; the SDK uses trusted publishing only
        for workflow in sorted(WORKFLOWS.glob("sdk-*.yml")):
            with self.subTest(workflow=workflow.name):
                text = code(workflow.read_text())
                self.assertNotIn("secrets.", text)
                self.assertNotIn("NUGET_API_KEY }}", text.replace("steps.login.outputs.NUGET_API_KEY", ""))

    def test_release_is_triggered_by_the_prefixed_tag_only(self):
        self.assertIn("tags: ['sdk-dotnet-v*']", self.text)
        self.assertIn("^sdk-dotnet-v(0|[1-9][0-9]*)", self.text)
        self.assertNotIn("tags: ['v*']", self.text)

    def test_no_skip_duplicate(self):
        self.assertNotIn("--skip-duplicate", self.text)

    def test_trusted_publishing_and_environment(self):
        self.assertIn("environment: nuget-stable", self.text)
        self.assertIn("id-token: write", self.text)
        self.assertIn("NuGet/login@", self.text)

    def test_every_action_is_pinned_by_sha(self):
        for workflow in sorted(WORKFLOWS.glob("sdk-*.yml")):
            for use in re.findall(r"^\s*(?:-\s*)?uses:\s*(\S+)", code(workflow.read_text()), re.M):
                self.assertRegex(use, r"@[0-9a-f]{40}$", f"{workflow.name}: {use}")

    def test_checkouts_do_not_persist_credentials(self):
        for workflow in sorted(WORKFLOWS.glob("sdk-*.yml")):
            text = code(workflow.read_text())
            self.assertEqual(text.count("actions/checkout@"), text.count("persist-credentials: false"), workflow.name)

    def test_release_has_no_pull_request_trigger(self):
        self.assertNotIn("pull_request", self.text)

    def test_ci_uses_pull_request_not_pull_request_target_and_a_read_only_token(self):
        self.assertIn("pull_request:", self.ci)
        self.assertNotIn("pull_request_target", self.ci)
        self.assertRegex(self.ci, r"(?m)^permissions:\n  contents: read\n")

    def test_ci_runs_only_for_sdk_paths_and_checks_the_scope(self):
        paths = "paths: ['sdk/dotnet/**', '.github/workflows/sdk-ci.yml', '.github/workflows/sdk-release.yml']"
        self.assertEqual(2, self.ci.count(paths))
        self.assertIn("git diff --no-renames --name-status", self.ci)
        self.assertIn("scope:", self.ci)

    def run_scope(self, changes, base_sha=None):
        """Run the scope job's own script (extracted from sdk-ci.yml) in a scratch repository.

        changes = [(status, path)] with status A, M or D, applied to a base commit that holds every path listed as M or D.
        Returns (exit code, output).
        """
        match = re.search(r"- name: Every changed path is an SDK path\n(?:[^\n]*\n)*?\s+run: \|\n((?:          [^\n]*\n|\n)+)", self.ci + "\n")
        self.assertIsNotNone(match)
        script = "\n".join(line[10:] for line in match.group(1).splitlines())
        with tempfile.TemporaryDirectory() as tmp:
            repo = pathlib.Path(tmp)

            def git(*args):
                return subprocess.run(["git", *args], cwd=repo, check=True, capture_output=True, text=True).stdout.strip()

            git("init", "-q")
            git("config", "user.email", "t@example.com")
            git("config", "user.name", "t")
            for status, path in changes:
                if status in ("M", "D"):
                    (repo / path).parent.mkdir(parents=True, exist_ok=True)
                    (repo / path).write_text("one\n")
            (repo / "keep.txt").write_text("keep\n")
            git("add", "-A")
            git("commit", "-q", "-m", "base")
            base = git("rev-parse", "HEAD")
            for status, path in changes:
                target = repo / path
                if status == "D":
                    target.unlink()
                else:
                    target.parent.mkdir(parents=True, exist_ok=True)
                    target.write_text("two\n")
            git("add", "-A")
            git("commit", "-q", "--allow-empty", "-m", "head")
            head = git("rev-parse", "HEAD")
            env = dict(os.environ, BASE_SHA=base_sha or base, HEAD_SHA=head)
            result = subprocess.run(["bash", "-c", script], cwd=repo, env=env, capture_output=True, text=True)
            return result.returncode, result.stdout + result.stderr

    def test_scope_allows_the_sdk_folder_and_the_named_workflows(self):
        code_, _ = self.run_scope([("M", "sdk/dotnet/TabTabGo.Services.Generator/src/x.cs"), ("A", "sdk/dotnet/new/y.cs"),
                                   ("M", ".github/workflows/sdk-ci.yml"), ("A", ".github/workflows/sdk-release.yml")])
        self.assertEqual(0, code_, _)

    def test_scope_flags_every_other_path(self):
        for path in ("README.md", "src/index.ts", ".github/workflows/container_app_deployment.yml", ".github/workflows/sdk-foo.yml",
                     ".github/workflows/sdk-ci.yml.bak", ".github/workflows/sub/sdk-ci.yml", "sdk/other/x.cs", "sdk/dotnetx/y.cs"):
            with self.subTest(path=path):
                code_, output = self.run_scope([("A", path)])
                self.assertEqual(1, code_)
                self.assertIn(path, output)

    def test_scope_allows_only_the_deletion_of_the_old_publish_workflow(self):
        old = ".github/workflows/sdk-nuget-publish.yml"
        self.assertEqual(0, self.run_scope([("D", old)])[0])
        self.assertEqual(1, self.run_scope([("M", old)])[0])
        self.assertEqual(1, self.run_scope([("A", old)])[0])

    def test_scope_counts_a_move_into_the_sdk_folder_as_a_change_of_the_source_path(self):
        # a rename must not hide that a service file was removed
        code_, output = self.run_scope([("D", "src/server.ts"), ("A", "sdk/dotnet/server.ts")])
        self.assertEqual(1, code_)
        self.assertIn("src/server.ts", output)

    def test_scope_fails_closed_when_the_diff_cannot_be_computed(self):
        code_, output = self.run_scope([("M", "sdk/dotnet/a.cs")], base_sha="0" * 40)
        self.assertNotEqual(0, code_)

    def test_patch_releases_tolerate_only_the_assembly_version_difference(self):
        props = (SDK_ROOT / "Directory.Build.props").read_text()
        self.assertIn("<EnableStrictModeForBaselineValidation Condition=\"'$(_ApiCompatStrict)' == 'true'\">true<", props)
        self.assertIn("<NoWarn Condition=\"'$(_ApiCompatStrict)' == 'true'\">$(NoWarn);CP0003</NoWarn>", props)

    def job(self, name):
        match = re.search(rf"^  {re.escape(name)}:\n(.*?)(?=^  [a-z][\w-]*:\n|\Z)", self.text, re.M | re.S)
        self.assertIsNotNone(match, name)
        return match.group(1)

    def test_publish_checks_out_before_it_downloads_and_downloads_outside_the_workspace(self):
        publish = self.job("publish")
        # actions/checkout empties a workspace that has no .git: a download made before it would be wiped
        self.assertLess(publish.index("actions/checkout@"), publish.index("actions/download-artifact@"))
        self.assertRegex(publish, r"path: \$\{\{ runner\.temp \}\}/out")
        self.assertNotIn("check_pack_output.py out ", publish)
        self.assertNotIn('"out/', publish)
        self.assertIn('"$RUNNER_TEMP/out/', publish)

    def test_publish_trusts_the_resolved_commit_not_the_movable_tag(self):
        publish = self.job("publish")
        self.assertIn("ref: ${{ needs.guard.outputs.sha }}", publish)
        self.assertNotIn("refs/tags/", publish)

    def test_github_release_checks_that_the_tag_still_points_at_the_published_commit(self):
        release = self.job("github-release")
        self.assertIn("git/ref/tags/", release)
        self.assertIn("git/tags/", release)  # annotated tags are dereferenced
        self.assertIn("SHA: ${{ needs.guard.outputs.sha }}", release)
        self.assertLess(release.index('"$resolved" != "$SHA"'), release.index("gh release create"))

    def test_github_release_never_becomes_the_latest_release_of_the_repository(self):
        # the repository also holds a service: the Releases page "Latest" must not point at an SDK tag
        self.assertIn("--latest=false", self.job("github-release"))

    def test_publish_runs_only_on_an_explicit_false_dry_run(self):
        self.assertIn("if: needs.guard.outputs.dry_run == 'false'", self.job("publish"))
        self.assertNotIn("dry_run != 'true'", self.text)

    def test_expected_packages_come_from_one_file(self):
        self.assertNotIn("EXPECTED_PACKAGES", self.text)
        ids = (SCRIPTS / "expected-packages.txt").read_text().split()
        self.assertEqual(len(ids), len(set(ids)))
        self.assertEqual(ids, ["TabTabGo.Services.Generator"])
        self.assertGreaterEqual(self.text.count("expected-packages.txt"), 3)

    def test_publish_reads_the_package_list_through_the_inspectors_parser(self):
        publish = self.job("publish")
        # a comment line in the list must neither pass the inspection and then stop the push loop, nor reach `dotnet nuget push`
        self.assertEqual(publish.count("check_pack_output.py list-ids"), 2)

    def test_packages_are_inspected_for_the_icon_and_the_mit_licence_before_and_after_the_artifact_hop(self):
        self.assertEqual(self.text.count("--license MIT"), 2)
        self.assertEqual(self.text.count("--require-icon 1bae9f54d2d45b92e697c835ff116f318d4f27aaf7c0fc4120aa76a561baf830"), 2)

    def test_the_tag_major_selects_the_target_framework_via_the_props(self):
        # one target framework per line: the release line changes this one value together with Directory.Build.props
        tfm = re.search(r"--tfm (net\d+\.0)", self.text).group(1)
        props = (SDK_ROOT / "Directory.Build.props").read_text()
        self.assertIn(f"<TargetFramework>{tfm}</TargetFramework>", props)

    def test_icon_file_is_the_tabtabgo_logo(self):
        digest = hashlib.sha256((SDK_ROOT / "assets" / "logo@32.png").read_bytes()).hexdigest()
        self.assertEqual("1bae9f54d2d45b92e697c835ff116f318d4f27aaf7c0fc4120aa76a561baf830", digest)

    def test_sdk_license_is_mit_and_not_packed(self):
        self.assertTrue((SDK_ROOT / "LICENSE").read_text().startswith("MIT License"))
        self.assertIn("Copyright (c) TabTabGo", (SDK_ROOT / "LICENSE").read_text())
        self.assertNotIn("LICENSE", (SDK_ROOT / "Directory.Build.props").read_text().replace("PackageLicenseExpression", ""))

    def test_ci_does_not_hide_the_version_script_exit_code(self):
        self.assertNotIn('--version "$(python3', self.ci)
        self.assertIn('version="$(python3 scripts/release_verify.py version)"', self.ci)
        self.assertIn("scripts/expected-packages.txt", self.ci)


if __name__ == "__main__":
    unittest.main()
