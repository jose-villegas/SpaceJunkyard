"""What differs between projects and between PCs, in one place.

    python -I settings.py          which project this checkout is, what fits it, what is not checked
    python -I settings.py uses     how often each script here was used in the last 30 days

Project values: projects/default.json, then projects/<name>/project.json over it, key by key.
Values of this PC: machine.json in the root of this repository (never committed; see machine.example.json).
"""
import datetime
import json
import os
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
PROJECTS = ROOT / "projects"


def _read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def plain(text):
    """Foreign text (file names, links, source lines) on one line. GitHub obeys "::" at the start of a line in a log and
    "##[" anywhere in it, so neither may come from what is being checked."""
    return re.sub(r"[\x00-\x1f\x7f-\x9f\u2028\u2029]", "?", str(text)).replace("##[", "# #[")


def block(text):
    """The same for output of several lines: each gets a mark in front."""
    return "\n".join("| " + plain(line) for line in re.split(r"\r\n|\r|\n", str(text).rstrip()))


def _git(cwd, *args):
    run = subprocess.run(["git", *args], cwd=cwd, capture_output=True, encoding="utf-8", errors="replace")
    return run.stdout.strip() if run.returncode == 0 else ""


def project_root(cwd="."):
    """The nearest folder upwards with ProjectSettings, so a Unity project may lie in a subfolder of its repository."""
    here = Path(cwd).resolve()
    for folder in (here, *here.parents):
        if (folder / "ProjectSettings").is_dir() or (folder / ".git").exists():
            return folder
    return here


def repository(cwd):
    """The name of the repository, the same in every worktree of it."""
    url = _git(cwd, "remote", "get-url", "origin")
    if url:
        url = re.sub(r"[/\\]\.git$", "", url.rstrip("/\\"))
        return re.sub(r"\.git$", "", re.split(r"[/\\:]", url)[-1])
    common = _git(cwd, "rev-parse", "--path-format=absolute", "--git-common-dir")
    return Path(common).parent.name if common else Path(cwd).name


def folder_for(cwd):
    """The project's folder here, or None. A name given by hand must exist; a guess may miss."""
    name = os.environ.get("UNITY_DEV_PROJECT") or _git(cwd, "config", "--get", "unitydev.project")
    if name:
        if not (PROJECTS / name / "project.json").is_file():
            sys.exit(f"No project '{name}' in {PROJECTS}")
        return PROJECTS / name
    repo = repository(cwd).lower()
    for file in sorted(PROJECTS.glob("*/project.json")):
        if repo in [r.lower() for r in _read(file).get("repositories", [])]:
            return file.parent
    return None


def guess_architecture(cwd):
    """The add-on that Packages/manifest.json points to, or None. VContainer is a hint for MVC, not a proof."""
    try:
        packages = _read(Path(cwd) / "Packages/manifest.json").get("dependencies", {})
    except (OSError, ValueError):
        return None
    if "com.unity.entities" in packages:
        return "ecs"
    return "mvc" if "jp.hadashikick.vcontainer" in packages else None


def load(name=None, cwd="."):
    """The values of a project, by its folder name here or by the checkout one stands in."""
    cwd = project_root(cwd)
    folder = PROJECTS / name if name else folder_for(cwd)
    values = _read(PROJECTS / "default.json")
    if folder:
        values.update(_read(folder / "project.json"))
    values["folder"] = folder.name if folder else None
    values["title"] = values["title"] or repository(cwd)
    if not folder:
        values["architecture"] = guess_architecture(cwd)
        values["source"] = next((s for s in ("Assets/Source", "Assets/Scripts") if (Path(cwd) / s).is_dir()), "Assets")
    return values


def machine():
    """The values of this PC; empty where there is no machine.json. The checks work without it."""
    file = Path(os.environ.get("UNITY_DEV_MACHINE") or ROOT / "machine.json")
    return _read(file) if file.is_file() else {}


def need_machine():
    values = machine()
    if not values.get("work"):
        sys.exit(f"This tool needs {ROOT / 'machine.json'}. Copy machine.example.json and fill it in.")
    return values


def state(name):
    """A file that changes while the tools work. It stays outside this repository."""
    values = need_machine()
    return Path(values["work"]) / (values.get("state_prefix", "") + name)


def count(script):
    """One line per use, for workflow/tool-look.md. Never in the way of the work itself."""
    try:
        work = machine().get("work")
        if work:
            with open(Path(work) / "unity-dev-uses.log", "a", encoding="utf-8") as log:
                log.write(f"{datetime.date.today()} {Path(script).name}\n")
    except (OSError, ValueError):
        pass


def uses(days=30):
    log = Path(need_machine()["work"]) / "unity-dev-uses.log"
    since = str(datetime.date.today() - datetime.timedelta(days=days))
    lines = [line.split(maxsplit=1) for line in log.read_text(encoding="utf-8").splitlines()] if log.exists() else []
    names = [name for date, name in (line for line in lines if len(line) == 2) if date >= since]
    # settings.py is a module of the others; machine.ps1 too.
    known = {p.name for p in [*(ROOT / "checks").glob("*.py"), *(ROOT / "tools").glob("*.p*")]} - {
        "settings.py", "machine.ps1"}
    for name in sorted(known | set(names), key=lambda n: (-names.count(n), n)):
        print(f"{names.count(name):5}  {name}")


def show():
    top = project_root()
    p = load(cwd=top)
    print(f"{p['title']}: " + (f"projects/{p['folder']}" if p["folder"] else "no folder here yet, safe defaults"))
    print(f"source {p['source']}, architecture {p['architecture'] or 'not named: follow the code that is there, ask only if it contradicts itself'}, "
          f"tests {' '.join(p['test_platforms'])}")
    if not p["namespace"]:
        print("NOT CHECKED: namespaces (no 'namespace' in project.json)")
    hooks = _git(top, "config", "--get", "core.hooksPath")
    print(f"hooks: {hooks or 'none set'}")
    print("read always: " + ", ".join(reading(p)))
    print("the project's own guides win over these: " + (", ".join(p["guides"]) or "look for AGENTS.md, CLAUDE.md, README.md"))
    print(f"review: {p['review']}; merge: {p['merge']}; tasks: {p['tasks']}")


def reading(p):
    """The texts for every session of this project, as paths in this repository."""
    files = list(p["always"])
    if p["architecture"] and f"rules/{p['architecture']}.md" not in files:
        files.append(f"rules/{p['architecture']}.md")
    return files


if __name__ == "__main__":
    uses() if sys.argv[1:] == ["uses"] else show()
