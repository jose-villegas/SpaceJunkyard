"""Pull request descriptions: a template, pictures on their own branch, and a check.

    python pr_body.py new > body.md
    python pr_body.py media <task> before.png after.png   # prints pinned image links
    python pr_body.py check body.md [--base origin/main] [--visual|--no-visual]
    gh pr create --body-file body.md   (or gh pr edit <n> --body-file body.md)

Run from a checkout or worktree of the project; its values come from project.json, see settings.py.
"""
import argparse
import io
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

KIT = Path(__file__).resolve().parent
sys.path.insert(0, str(KIT))
import settings  # noqa: E402
from settings import block, plain  # noqa: E402

PROJECT = settings.load()
MEDIA_BRANCH = PROJECT["media_branch"]
MAX_WIDTH = 1600
MAX_IMAGE_BYTES = 900_000
SUMMARY_WORDS = 70
PROSE_WORDS = 120
CHECKS_WORDS = 160
MAX_ROWS = 12
VISUAL = re.compile(PROJECT["visual_paths"], re.I)

TEMPLATE = """<!-- fill: one paragraph of 1-3 sentences: what the player sees or gets, and why. -->

<!-- fill: the main picture or GIF from `pr_body.py media`; delete when nothing is visible. -->

| Piece | Before | After |
|---|---|---|
<!-- block: one row per part of the change. Pictures go in the cells for visible changes, numbers for speed or size. -->

<!-- fill: a mermaid diagram only for a sequence or dependency; otherwise delete this line. -->

<details><summary>Checks</summary>

<!-- fill: at most five bullets: tests passed, fail-first, a timing table, what is still unverified. -->

</details>
"""
if PROJECT["task_pattern"]:
    TEMPLATE += f"\nTask: <!-- fill: the {PROJECT['tasks'].split()[0]} id, e.g. {PROJECT['task_example']} -->\n"


def git(*args, data=None, env=None):
    run = subprocess.run(["git", *args], input=data, capture_output=True,
                         env={**os.environ, **(env or {})})
    if run.returncode:
        raise RuntimeError(plain(f"git {' '.join(args)}: {run.stderr.decode(errors='replace').strip()}"))
    return run.stdout.decode("utf-8").strip()


def slug():
    url = git("remote", "get-url", "origin")
    return re.sub(r"\.git$", "", re.sub(r"^.*github\.com[:/]", "", url))


def shrink(path):
    """Game captures only. Stills become WebP at most MAX_WIDTH wide; GIFs keep their motion."""
    from PIL import Image
    image = Image.open(path)
    if path.suffix.lower() == ".gif":
        return path.read_bytes(), ".gif"
    if image.width > MAX_WIDTH:
        image = image.resize((MAX_WIDTH, round(image.height * MAX_WIDTH / image.width)), Image.LANCZOS)
    out = io.BytesIO()
    image.save(out, "WEBP", quality=88, method=6)
    return out.getvalue(), ".webp"


def media(key, files):
    if not re.fullmatch(r"[A-Za-z0-9._-]+", key):
        sys.exit(f"Use the task id or PR number as the folder, e.g. {PROJECT['task_example'] or 12}")
    blobs = []
    for name in files:
        path = Path(name)
        data, suffix = shrink(path)
        if len(data) > MAX_IMAGE_BYTES:
            sys.exit(f"{path.name} is {len(data) // 1024} KiB after shrinking; crop it or shorten the GIF.")
        sha = git("hash-object", "-w", "--stdin", data=data)
        blobs.append((f"{key}/{re.sub(r'[^A-Za-z0-9._-]+', '-', path.stem)}{suffix}", sha))
    for _ in range(5):
        remote = subprocess.run(["git", "fetch", "--quiet", "origin",
                                 f"+refs/heads/{MEDIA_BRANCH}:refs/remotes/origin/{MEDIA_BRANCH}"],
                                capture_output=True).returncode == 0
        parent = git("rev-parse", f"origin/{MEDIA_BRANCH}") if remote else None
        with tempfile.TemporaryDirectory(prefix="unity-dev-media-") as folder:
            env = {"GIT_INDEX_FILE": str(Path(folder) / "index")}
            if parent:
                git("read-tree", parent, env=env)
            for target, sha in blobs:
                git("update-index", "--add", "--cacheinfo", f"100644,{sha},{target}", env=env)
            tree = git("write-tree", env=env)
        message = f"Pictures for {key}"
        commit = git("commit-tree", tree, *(["-p", parent] if parent else []), "-m", message)
        push = subprocess.run(["git", "push", "--quiet", "origin", f"{commit}:refs/heads/{MEDIA_BRANCH}"],
                              capture_output=True, encoding="utf-8")
        if push.returncode == 0:
            base = f"https://raw.githubusercontent.com/{slug()}/{commit}"
            for target, _ in blobs:
                alt = Path(target).stem.replace("-", " ")
                print(f"![{alt}]({base}/{target})")
            return 0
        print(block(push.stderr), file=sys.stderr)
    sys.exit("Could not push the pictures after five tries.")


def strip_blocks(text):
    """Return (prose outside tables, pictures, code, comments and checks; the checks text)."""
    checks = "\n".join(re.findall(r"<details>(.*?)</details>", text, re.S))
    rest = re.sub(r"<details>.*?</details>", "", text, flags=re.S)
    rest = re.sub(r"```.*?```", "", rest, flags=re.S)
    rest = re.sub(r"<!--.*?-->", "", rest, flags=re.S)
    keep = [line for line in rest.splitlines()
            if not line.lstrip().startswith(("|", "#", "![", "<", "Task:"))]
    return "\n".join(keep), checks


def words(text):
    text = re.sub(r"!\[[^\]]*\]\([^)]*\)|<[^>]+>|\|[^\n]*", " ", text)
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)
    return len(re.findall(r"[^\s`*_]+", text))


def table_rows(text):
    """The number of rows of each table; 0 also when GitHub would not show it as one: no head, or no line of the same width."""
    text = re.sub(r"```.*?```|<!--.*?-->", "", text, flags=re.S)
    sizes = []
    for table in re.findall(r"(?:^\|.*\|[ \t]*(?:\n|$))+", text, re.M):
        lines = table.replace("\\|", "").splitlines()
        shown = (len(lines) > 1 and re.fullmatch(r"\|(\s*:?-+:?\s*\|)+\s*", lines[1])
                 and lines[0].count("|") == lines[1].count("|"))
        sizes.append(len(lines) - 2 if shown else 0)
    return sizes


def last_words(text):
    """The last line that shows words; pictures, tags and comments have none."""
    text = re.sub(r"<!--.*?-->", "", text, flags=re.S)
    return next((line for line in reversed(text.splitlines()) if re.sub(r"!\[[^\]]*\]\([^)]*\)|<[^>]+>", "", line).strip()), "")


def visual_change(base):
    names = git("diff", "--name-only", "-z", f"{base}...HEAD").split("\0")
    return [name for name in names if VISUAL.search(name)]


def check(file, base, visual, *, feature=False, draft=False):
    text = Path(file).read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    problems = []
    if re.search(r"<!--\s*(fill|block)", text):
        problems.append("a template marker is left in")
    summary = next((part for part in re.split(r"\n\s*\n", text.strip())
                    if part.strip() and not part.lstrip().startswith(("<", "#", "|", "!["))), "")
    sentences = len(re.findall(r"[.!?](\s|$)", summary))
    if feature:
        if sentences != 1 or words(summary) > SUMMARY_WORDS or "\n" in summary:
            problems.append("open with one sentence on what the player gets")
        ticks = re.findall(r"^- \[([ xX])\] \S", text, re.M)
        if draft and not ticks:
            problems.append("list what is missing with '- [ ]' items")
        if not draft and " " in ticks:
            problems.append("finish the unchecked items before review")
    elif not summary or sentences > 3 or words(summary) > SUMMARY_WORDS:
        problems.append(f"open with one paragraph of 1-3 sentences, at most {SUMMARY_WORDS} words "
                        f"(found {sentences} sentences, {words(summary)} words)")
    sizes = table_rows(text)
    rows = sum(sizes)
    if not sizes and not feature:
        problems.append("add a table (Piece | Before | After)")
    elif 0 in sizes:
        problems.append("a table needs its head, the line under it and a row")
    if any(size > MAX_ROWS for size in sizes):
        problems.append(f"a table has {max(sizes)} rows; at most {MAX_ROWS}, split or trim it")
    prose, checks = strip_blocks(text)
    if words(prose) > PROSE_WORDS:
        problems.append(f"{words(prose)} words of prose; at most {PROSE_WORDS}. Move comparisons into the table")
    if words(checks) > CHECKS_WORDS:
        problems.append(f"{words(checks)} words in Checks; at most {CHECKS_WORDS}")
    if PROJECT["task_pattern"] and not re.fullmatch(rf"Task: (?:{PROJECT['task_pattern']})\s*", last_words(text)):
        problems.append(f"end with 'Task: {PROJECT['task_hint']}'")
    if re.search(r"(?<![A-Za-z])[A-Za-z]:[\\/]|AppData|/Temp/|\\Temp\\", text):
        problems.append("a local file path is in the text; link pictures through `media` instead")
    images = re.findall(r"!\[[^\]]*\]\(([^)]+)\)|<img[^>]+src=\"([^\"]+)\"", text)
    urls = [a or b for a, b in images]
    loose = [url for url in urls if not re.search(r"/[0-9a-f]{40}/", url)]
    if loose:
        problems.append(f"pin pictures to a commit (use `media`): {loose[0]}")
    touched = ["(flag)"] if visual else []
    if visual is None and not draft:
        touched = visual_change(base)
    if touched and not urls:
        problems.append(f"visible change ({touched[0]}) without a picture; add before/after pictures")
    if re.search(r"^\s*```+\s*mermaid", text, re.M):
        with tempfile.TemporaryDirectory(prefix="unity-dev-prbody-") as folder:
            copy = Path(folder) / "body.md"
            copy.write_text(text, encoding="utf-8")
            if subprocess.run(["node", KIT / "validate-mermaid.mjs", copy]).returncode:
                problems.append("a mermaid diagram does not render")
    for problem in problems:
        print(plain(f"{file}: {problem}"))
    print(f"{file}: {'OK' if not problems else f'{len(problems)} problem(s)'}; "
          f"{words(prose)} prose words, {rows} table rows, {len(urls)} pictures.")
    return int(bool(problems))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="mode", required=True)
    sub.add_parser("new")
    up = sub.add_parser("media")
    up.add_argument("key")
    up.add_argument("files", nargs="+")
    ck = sub.add_parser("check")
    ck.add_argument("file")
    ck.add_argument("--base", default="origin/main")
    ck.add_argument("--visual", dest="visual", action="store_true", default=None)
    ck.add_argument("--no-visual", dest="visual", action="store_false")
    ck.add_argument("--feature", action="store_true")
    ck.add_argument("--draft", action="store_true")
    args = parser.parse_args()
    # A Windows console may lack the letters of a file name.
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    settings.count(__file__)
    if args.mode == "new":
        sys.stdout.write(TEMPLATE)
        return 0
    if args.mode == "media":
        return media(args.key, args.files)
    return check(args.file, args.base, args.visual, feature=args.feature or args.draft, draft=args.draft)


if __name__ == "__main__":
    sys.exit(main())
