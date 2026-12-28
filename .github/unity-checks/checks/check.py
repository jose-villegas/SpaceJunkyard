"""The checks before a commit and a push. Run from a checkout of a Unity project or a folder in it.

What differs between projects comes from projects/<name>/project.json, see settings.py."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

KIT = Path(__file__).resolve().parent
sys.path.insert(0, str(KIT))
import settings  # noqa: E402
import style_audit as audit  # noqa: E402
from settings import block, plain  # noqa: E402

# Pull request pictures live on their own history, with no game inputs, so pushing them needs no Unity run.
MEDIA_REF = "refs/heads/pr-media"
PROJECT = {}  # set by configure()
UNITY_INPUTS = ("Assets/", "Packages/", "ProjectSettings/")


def configure(project):
    global PROJECT, MEDIA_REF
    PROJECT = project
    MEDIA_REF = f"refs/heads/{project['media_branch']}"


def git(*args):
    return subprocess.check_output(["git", *args]).decode("utf-8")


def paths(*args):
    return set(filter(None, git(*args).split("\0")))


def changed(staged):
    flags = ["--cached"] if staged else ["HEAD"]
    names = paths("diff", *flags, "--relative", "--name-only", "-z", "--diff-filter=ACMRT")
    if not staged:
        names |= paths("ls-files", "-z", "--others", "--exclude-standard")
    return sorted(names)


def changed_lines(staged):
    """{file: its new or changed line numbers} against HEAD. A file that is not in it is new as a whole."""
    diff = ["git", "diff", "--cached" if staged else "HEAD", "--relative", "-M", "--diff-filter=ACMR"]
    names = [name for name in git(*diff[1:], "--name-only", "-z", "--", "*.cs").split("\0") if name]
    text = subprocess.check_output([*diff, "-U0", "--no-ext-diff", "--no-color", "--", "*.cs"]).decode("utf-8", "replace")
    # Names come from the list alone, since the text puts quotes around some. Both have the same order.
    parts = re.split(r"^diff --git .*$", text, flags=re.M)[1:]
    if len(parts) != len(names):
        return {}
    found = {}
    for name, part in zip(names, parts):
        found[name] = set()
        for start, count in re.findall(r"^@@ -\S+ \+(\d+)(?:,(\d+))? @@", part, re.M):
            found[name].update(range(int(start), int(start) + int(count or 1)))
    return found


def on_changed_lines(issues, root, staged):
    """Only new lines count; the other findings are listed, since a change can cause one on a line it did not touch.
    An old mark that switches off the look for copies always counts: it hides new copies below it."""
    lines = changed_lines(staged)
    mine, others = [], []
    for issue in issues:
        name = Path(issue.file).relative_to(root).as_posix()
        counts = name not in lines or issue.line in lines[name] or issue.rule == "clone-ignored"
        (mine if counts else others).append(issue)
    if others:
        print(f"Not counted: {len(others)} style findings on lines you did not change. "
              "Fix those your change caused, for example a method it made too complex; mention the rest.")
        # Complexity first: it is reported at the head of the method, wherever the change was.
        others.sort(key=lambda issue: issue.rule != "cognitive-complexity")
        for issue in others[:10]:
            print(plain(f"  {Path(issue.file).relative_to(root).as_posix()}:{issue.line}: {issue.rule}"))
        if len(others) > 10:
            print(f"  and {len(others) - 10} more")
    return mine


def export_files(root, names, ref=""):
    """Materialize exact blobs, including partially staged files, without touching the checkout."""
    specs = [f"{ref}:./{name}" for name in sorted(names)]  # "./": from the project, not the repository
    if not specs:
        return
    data = subprocess.check_output(["git", "cat-file", "--batch", "-z"],
                                   input=("\0".join(specs) + "\0").encode())
    offset = 0
    for spec in specs:
        end = data.index(b"\n", offset)
        header = data[offset:end].split()
        if len(header) != 3 or header[1] != b"blob":
            sys.exit(plain(f"Could not read {spec} from Git"))
        offset = end + 1
        size = int(header[2])
        target = root / spec.split(":", 1)[1]
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data[offset:offset + size])
        offset += size + 1


def left_out(scan, root, scratch):
    """The C# files jscpd does not read, with the same limits. It drops some without a word, such as files that are not UTF-8."""
    names = paths("ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", PROJECT["source"])
    # This mode only lists. With 1 and strict it also names files too short to hold a copy, so whatever is missing was dropped.
    subprocess.run([*scan, "--mode", "strict", "--min-lines", "1", "--min-tokens", "1", "--complexity", "--summary-top", "1000000",
                    "--reporters", "json", "--output", scratch / "read", PROJECT["source"]],
                   cwd=root, stdout=subprocess.DEVNULL, check=True)
    report = json.loads((scratch / "read/jscpd-complexity.json").read_text(encoding="utf-8"))
    read = {f"{PROJECT['source']}/{file['path']}" for file in report["summary"]["files"]}
    # jscpd writes a backslash in a name as a slash.
    return [name for name in sorted(names)
            if name.endswith(".cs") and name.replace("\\", "/") not in read and (root / name).is_file()
            and (root / name).read_bytes().strip()]


def clones(root, scratch):
    """Compare the full source snapshot against HEAD, including unchanged originals."""
    cli = KIT / "node_modules/jscpd/run-jscpd.js"
    if not cli.exists():
        sys.exit(f"Missing jscpd. Run npm ci --ignore-scripts in {KIT}")
    # Far above any source file. By itself jscpd leaves out what is over 1 MB, and a .jscpd.json could set less.
    scan = ["node", cli, "--format", "csharp", "--no-colors", "--max-size", "100mb", "--max-lines", "10000000"]
    missing = left_out(scan, root, scratch)
    for name in missing:
        print(plain(f"Not compared, so nothing is proved: {name}"))
    if missing:
        print("jscpd left these files out. They are no UTF-8 text, or a setting of the project hides them.")
        return True
    args = [*scan, "--mode", "weak", "--min-lines", str(PROJECT["clone_lines"]),
            "--min-tokens", str(PROJECT["clone_tokens"]), "--output", scratch / "report"]
    before = scratch / "before"
    has_head = subprocess.run(["git", "rev-parse", "--verify", "--quiet", "HEAD"],
                              stdout=subprocess.DEVNULL).returncode == 0
    names = paths("ls-tree", "-r", "--name-only", "-z", "HEAD", "--", PROJECT["source"]) if has_head else set()
    sources = {f for f in names if f.endswith(".cs")}
    if sources:
        export_files(before, sources, "HEAD")
        args += ["--baseline", scratch / "baseline.json"]
        subprocess.run([*args, "--update-baseline", "--reporters", "silent", PROJECT["source"]],
                       cwd=before, stdout=subprocess.DEVNULL, check=True)
        args += ["--fail-on-new-clones=0", "--new-only"]
    else:
        args += ["--exit-code=1"]
    run = subprocess.run([*args, "--reporters", "console", PROJECT["source"]],
                         cwd=root, stdout=subprocess.PIPE, encoding="utf-8")
    if run.returncode:
        print(block(run.stdout))
        print("jscpd failed: resolve new duplication or scanner errors.")
        return True
    print(f"jscpd: no new C# clones ({PROJECT['clone_lines']} lines / {PROJECT['clone_tokens']} tokens).")
    return False


def own_auditor(root, cs):
    """The project's own auditor, once per file, on the same files as our rules would see. True if it found something."""
    script = root / PROJECT["auditor"]
    if not script.is_file():
        sys.exit(f"{PROJECT['auditor']} is named in project.json but is not in the checkout.")
    failed = False
    for name in cs:
        run = subprocess.run([sys.executable, "-B", script, "--file", name], cwd=root, encoding="utf-8",
                             errors="replace", stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                             env={**os.environ, "PYTHONIOENCODING": "utf-8"})
        if run.returncode:
            failed = True
            print(f"{plain(name)}\n{block(run.stdout)}")
    return failed


def check(staged):
    files = changed(staged)
    source = PROJECT["source"]
    cs = [f for f in files if f.startswith(source + "/") and f.endswith(".cs")]
    md = [f for f in files if f.lower().endswith(".md")]
    result = audit.AuditResult()
    with tempfile.TemporaryDirectory(prefix="unity-dev-audit-") as folder:
        scratch = Path(folder)
        root = scratch / "index" if staged else Path.cwd()
        if staged:
            # Scan the staged type hierarchy as well, even with partially staged files.
            sources = paths("ls-files", "-z", "--", source + "/*.cs") if cs else set()
            if cs and PROJECT["auditor"]:
                sources |= paths("ls-files", "-z", "--", PROJECT["auditor"], *PROJECT["auditor_needs"])
            export_files(root, sources.union(md))
        audit.configure(PROJECT, root)
        own_failure = bool(cs and PROJECT["auditor"]) and own_auditor(root, cs)
        # The look for copied code runs beside a project's own auditor too, so nothing may switch it off there either.
        rules = [audit.check_clone_ignored] if PROJECT["auditor"] else audit.RULES.values()
        for name in cs:
            file = root / name
            lines = audit.read_lines(file)
            for rule in rules:
                rule(file, lines, result)
        if not PROJECT["count_old_style"]:
            result.violations = on_changed_lines(result.violations, root, staged)
        for issue in result.violations:
            name = Path(issue.file).relative_to(root).as_posix()
            print(plain(f"{name}:{issue.line}: {issue.rule}: {issue.message}"))
        clone_failure = bool(cs) and clones(root, scratch)
        diagrams = [name for name in md if re.search(
            r"^\s*```+\s*mermaid\s*$", audit.read_text(root / name), re.M)]
        if diagrams:
            subprocess.run(["node", KIT / "validate-mermaid.mjs",
                            *(root / name for name in diagrams)], cwd=root, check=True)
    print(f"{'Index' if staged else 'Working tree'}: {len(cs)} C# and {len(md)} Markdown files; "
          f"{len(result.violations)} style findings.")
    if PROJECT["auditor"]:
        print(f"Style: {PROJECT['auditor']} {'found something' if own_failure else 'is content'}.")
    elif cs and not PROJECT["namespace"]:
        print("NOT CHECKED: namespaces, this project has no 'namespace' in a project.json.")
    return int(bool(result.violations) or clone_failure or own_failure)


def unity_environment():
    """Hooks get GIT_DIR. Unity fetches packages with git, whose init would then mark this repository bare."""
    own = git("rev-parse", "--local-env-vars").split()
    return {name: value for name, value in os.environ.items() if name not in own}


def editor_path(version):
    """Unity's place comes from machine.json, or is where the Hub puts it."""
    home = settings.machine().get("unity_editors") or Path(os.environ["ProgramFiles"]) / "Unity/Hub/Editor"
    return Path(home) / version / "Editor/Unity.exe"


def tests():
    """Every platform the project names; the first red one ends the run."""
    for platform in PROJECT["test_platforms"]:
        if test(platform):
            return 1
    return 0


def test(platform):
    version = Path("ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    if not re.fullmatch(r"\d+\.\d+\.\d+[abfp]\d+", version):
        sys.exit("Invalid Unity editor version.")
    editor = editor_path(version)
    if Path("Temp/UnityLockfile").exists():
        sys.exit(f"Close this {PROJECT['title']} editor before running the batch tests.")
    out = Path(tempfile.mkdtemp(prefix="unity-dev-tests-"))
    xml = out / "results.xml"
    print(f"Unity {version} {platform}: {Path.cwd()}\nLogs: {out}", flush=True)
    run = subprocess.run([editor, "-batchmode", "-projectPath", Path.cwd(), "-runTests",
                          "-testPlatform", platform, "-testResults", xml,
                          "-logFile", out / "editor.log"], timeout=3900, env=unity_environment())
    if not xml.exists():
        sys.exit(f"No Unity results (exit {run.returncode}). See {out / 'editor.log'}")
    result = ET.parse(xml).getroot()
    print(" ".join(f"{key}={result.get(key)}" for key in ("result", "passed", "failed", "skipped")))
    for case in result.iter("test-case"):
        if case.get("result") == "Failed":
            print(f"{plain(case.get('fullname'))}\n{block(case.findtext('failure/message'))}")
    return int(run.returncode != 0 or result.get("result") != "Passed"
               or int(result.get("passed", 0)) == 0 or int(result.get("failed", 0)) > 0)


def media_only(commits):
    inside = git("rev-parse", "--show-prefix").strip()
    inputs = UNITY_INPUTS + tuple(inside + folder for folder in UNITY_INPUTS)
    for sha in commits:
        names = paths("ls-tree", "-r", "--full-tree", "--name-only", "-z", sha)
        game = sorted(name for name in names if name.startswith(inputs))
        if game:
            sys.exit(f"{MEDIA_REF} holds only pull request pictures; {sha[:9]} contains {plain(game[0])}.")
    print(f"{MEDIA_REF}: pictures only, no Unity run needed.")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["changed", "staged", "test", "push"])
    args = parser.parse_args()
    os.chdir(settings.project_root())
    settings.count(__file__)
    configure(settings.load())
    if not Path(PROJECT["source"]).is_dir():
        sys.exit(f"Expected a {PROJECT['title']} Unity checkout with {PROJECT['source']}.")
    if args.mode in ("changed", "staged"):
        return check(args.mode == "staged")
    if args.mode == "push":
        head = git("rev-parse", "HEAD").strip()
        lines = [line.split() for line in sys.stdin if line.strip()]
        updates = [line[1] for line in lines]
        commits = [sha for sha in updates if sha.strip("0")]
        if updates and not commits:
            return 0
        if lines and all(line[2] == MEDIA_REF for line in lines):
            return media_only(commits)
        if any(git("rev-parse", sha + "^{commit}").strip() != head for sha in commits):
            sys.exit("Check out the commit being pushed so Unity tests the correct code.")
        if git("status", "--porcelain", "--", "Assets", "Packages", "ProjectSettings"):
            sys.exit("Commit or set aside outstanding Unity changes before pushing; the test must cover HEAD.")
    return tests()


if __name__ == "__main__":
    sys.exit(main())
