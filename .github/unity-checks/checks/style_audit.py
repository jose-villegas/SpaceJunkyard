#!/usr/bin/env python3
"""
C# style audit, adapted from LunarDeploy 35179e9 (MIT, see LICENSE).

    python style_audit.py              # the whole source folder of the project one stands in
    python style_audit.py --file Foo   # files whose path contains "Foo"

Rules: namespace matches the folder, braces always, member and method ordering, cognitive
complexity, and no text that switches off the look for copied code. Source folder, namespace and limit come from project.json. Any finding fails the run (exit 1) and blocks the commit.
"""

from __future__ import annotations

import argparse
import io
import os
import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import settings  # noqa: E402

# Windows consoles default to cp1252, which cannot print the report's symbols.
for _stream in (sys.stdout, sys.stderr):
    try:
        _stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass

ROOT = Path.cwd()
SOURCE_ROOT = ROOT / "Assets" / "Source"
PROJECT = {}  # set by configure()


def configure(project, root=None):
    """Takes the values of one project. Call it before any rule runs."""
    global ROOT, SOURCE_ROOT, PROJECT, _COMPLEXITY_THRESHOLD, _PARENT_MAP, _LIFECYCLE_TYPES
    PROJECT = project
    ROOT = Path(root or Path.cwd())
    SOURCE_ROOT = ROOT / project["source"]
    _COMPLEXITY_THRESHOLD = project["complexity"]
    _PARENT_MAP = _LIFECYCLE_TYPES = None


@dataclass
class Violation:
    file: str
    line: int
    rule: str
    message: str


@dataclass
class AuditResult:
    violations: list[Violation] = field(default_factory=list)
    scanned: int = 0

    def add(self, v: Violation):
        self.violations.append(v)


def cs_files(root: Path):
    for p in sorted(root.rglob("*.cs")):
        # Relative parts: the repo itself may sit under a dot folder (.claude/worktrees/...).
        if not any(part.startswith(".") for part in p.relative_to(root).parts):
            yield p


def read_text(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8-sig")
    except UnicodeDecodeError as error:
        sys.exit(settings.plain(f"{path.relative_to(ROOT).as_posix()}: not UTF-8 (byte {error.start + 1}); save it as UTF-8."))


def read_lines(path: Path) -> list[str]:
    return io.StringIO(read_text(path)).readlines()


def expected_namespace(path: Path) -> str:
    parts = [p for p in path.relative_to(SOURCE_ROOT).parent.parts if p not in PROJECT["namespace_skip"]]
    if parts and parts[-1] in PROJECT["namespace_skip_last"]:
        parts.pop()
    named = PROJECT["namespace_exceptions"].get("/".join(parts))
    return ".".join([PROJECT["namespace"], *([named] if named else parts)])


def check_namespace(path: Path, lines: list[str], result: AuditResult):
    if path.name == "AssemblyInfo.cs" or not PROJECT["namespace"]:
        return
    expected = expected_namespace(path)
    for i, line in enumerate(lines, 1):
        m = re.match(r"^\s*namespace\s+([\w.]+)", line)
        if m:
            if m.group(1) != expected:
                result.add(Violation(str(path), i, "namespace", f"expected '{expected}', got '{m.group(1)}'"))
            return
    result.add(Violation(str(path), 1, "namespace", f"no namespace; expected '{expected}'"))


_BRACES_CONTROL_RE = re.compile(
    r"^\s*(if|else\s+if|else|for|foreach|while|using|lock|fixed)\s*(\(.*\))?\s*$")


def _braceless_bodies(lines: list[str]):
    """Yield (control_idx, body_idx) 0-based for each control statement whose body has no
    braces. body_idx is the first non-blank line after the (possibly multi-line) condition."""
    n = len(lines)
    i = 0
    while i < n:
        if _BRACES_CONTROL_RE.match(lines[i].rstrip()):
            paren_depth = lines[i].count("(") - lines[i].count(")")
            scan = i + 1
            while paren_depth > 0 and scan < n:
                paren_depth += lines[scan].count("(") - lines[scan].count(")")
                scan += 1
            j = scan
            while j < n and not lines[j].strip():
                j += 1
            if j < n:
                nxt = lines[j].strip()
                if not nxt.startswith("{") and not nxt.startswith("//"):
                    yield i, j
        i += 1


def check_braces_required(path: Path, lines: list[str], result: AuditResult):
    """Braces required for if/else/for/foreach/while/using/lock/fixed."""
    for ctrl, _ in _braceless_bodies(_code_view(lines)):
        result.add(Violation(str(path), ctrl + 1, "braces-required",
            f"control statement without braces: {lines[ctrl].strip()}"))
    for i, line in enumerate(_code_view(lines), 1):
        if re.match(r"^\s*(?:}\s*)?(?:else\s+)?(?:if|for|foreach|while)\s*\(", line):
            depth = 0
            for index, char in enumerate(line):
                if char == "(":
                    depth += 1
                elif char == ")":
                    depth -= 1
                    if depth == 0:
                        body = line[index + 1:].strip()
                        if body and body != ";" and not body.startswith("{"):
                            result.add(Violation(str(path), i, "braces-required",
                                f"inline control statement without braces: {lines[i - 1].strip()}"))
                        break


def check_member_ordering(path: Path, lines: list[str], result: AuditResult):
    """Basic member ordering: [SerializeField] before [Inject] before readonly before mutable before properties."""
    GROUP_CONST = 1
    GROUP_STATIC_READONLY = 2
    GROUP_SERIALIZE = 3
    GROUP_INJECT = 4
    GROUP_READONLY = 5
    GROUP_MUTABLE = 6
    GROUP_PROPERTY = 7

    last_group = 0
    in_class = False
    seen_method = False
    brace_depth = 0
    class_brace_depth = 0
    paren_depth = 0
    pp_stack = []  # saved seen_method per open #if — each preprocessor branch is its own ordering context

    # Scan a comment/string-blanked view so braces inside a string literal can't corrupt depth.
    code = _code_view(lines)
    for i, line in enumerate(code, 1):
        stripped = line.strip()

        brace_depth += stripped.count("{") - stripped.count("}")

        # A line that begins inside unclosed parens is a continuation of a multi-line expression or
        # signature (e.g. an AnimationCurve `= new(` initializer's Keyframe(...) lines), not a member
        # declaration — skip it so it can't be mistaken for a method/field.
        line_start_paren = paren_depth
        paren_depth += stripped.count("(") - stripped.count(")")

        if re.match(r"(?:public|internal|private|protected)?\s*(?:abstract\s+|sealed\s+|static\s+|partial\s+|readonly\s+|ref\s+)*(?:class|struct|interface|enum|record)\s+", stripped):
            in_class = True
            last_group = 0
            seen_method = False
            class_brace_depth = brace_depth
            continue

        if not in_class:
            continue

        # Only check direct class members (depth = class + 1)
        if brace_depth != class_brace_depth + 1:
            continue

        if line_start_paren > 0:
            continue

        # Each preprocessor branch is its own ordering context: an editor-only property inside an
        # `#if UNITY_EDITOR` block below the class's methods is fine (still on top *within its clause*).
        # `#if` opens a fresh context; `#else`/`#elif` restart the branch; `#endif` restores the outer one.
        if stripped.startswith("#if"):
            pp_stack.append((seen_method, last_group))
            seen_method = False
            last_group = 0
            continue
        if stripped.startswith("#endif"):
            if pp_stack:
                seen_method, last_group = pp_stack.pop()
            continue
        if stripped.startswith("#el"):
            seen_method = False
            last_group = 0
            continue

        # Skip methods, constructors, and property/field lines carrying a call — but record when a
        # method or constructor has begun, so a property declared below is flagged: properties belong in
        # the top block (fields → properties → constructors → methods). Requiring an access modifier +
        # name + "(" keeps stray calls in initialisers (new(...), Keyframe(...)) from tripping it.
        if "(" in stripped and ")" in stripped and "=" not in stripped.split("(")[0]:
            if re.match(r"\s*(?:public|private|protected|internal)[\w\s<>\[\],\.]*\s+\w+\s*\(", stripped):
                seen_method = True
            continue

        # Check previous line for attributes that may span to this line
        prev_stripped = code[i - 2].strip() if i >= 2 else ""
        has_serialize_above = "[SerializeField]" in prev_stripped
        has_inject_above = "[Inject]" in prev_stripped
        has_header_above = "[Header" in prev_stripped

        # Detect field declarations
        if re.match(r"\s*(private|public|protected|internal)\s+const\s+", stripped):
            group = GROUP_CONST
        elif re.match(r"\s*(private|public|protected|internal)?\s*static\s+readonly\s+", stripped):
            group = GROUP_STATIC_READONLY
        elif "[SerializeField]" in stripped or has_serialize_above:
            group = GROUP_SERIALIZE
        elif "[Inject]" in stripped and ";" in stripped:
            group = GROUP_INJECT
        elif has_inject_above and ";" in stripped:
            group = GROUP_INJECT
        elif re.match(r"\s*(private|public|protected|internal)\s+readonly\s+", stripped):
            group = GROUP_READONLY
        elif re.match(r"\s*(private|public|protected|internal)\s+\w+[\w<>\[\],\s]*\s+_\w+\s*[;=]", stripped):
            if "[SerializeField]" not in stripped and "[Inject]" not in stripped and not has_serialize_above and not has_inject_above:
                group = GROUP_MUTABLE
            else:
                continue
        elif "=>" in stripped and ";" in stripped and not stripped.startswith("//"):
            # Expression-body property (e.g. `internal Foo Bar => _bar;`)
            if re.match(r"\s*(private|public|protected|internal)\s+\S+.*\s+=>\s+", stripped):
                group = GROUP_PROPERTY
                if seen_method:
                    result.add(Violation(str(path), i, "member-ordering",
                        "property declared after a method — move it to the top block with the other properties"))
            else:
                continue
        else:
            continue

        if group < last_group:
            group_names = {1: "const", 2: "static readonly", 3: "[SerializeField]",
                          4: "[Inject]", 5: "readonly", 6: "mutable", 7: "property"}
            result.add(Violation(str(path), i, "member-ordering",
                f"{group_names.get(group, '?')} field after {group_names.get(last_group, '?')} field"))
        last_group = group


LIFECYCLE_ORDER = {
    "Awake": 0, "OnEnable": 1, "Start": 2, "Update": 3, "FixedUpdate": 4,
    "LateUpdate": 5,
    "OnPreCull": 6, "OnPreRender": 7, "OnRenderObject": 8, "OnPostRender": 9,
    "OnRenderImage": 10,
    "OnDisable": 11, "OnDestroy": 12,
}
# Excluded on purpose:
#   "Reset" — a public Reset() is far more often a custom method than Unity's editor callback.
#   OnDrawGizmos / OnDrawGizmosSelected — editor-only debug draws, idiomatically grouped with
#     their private gizmo helpers at the end of the file; ordering them is noise, not value.


LIFECYCLE_NAMES = set(LIFECYCLE_ORDER) | {
    "OnApplicationPause", "OnApplicationQuit", "OnApplicationFocus",
    "OnValidate", "OnGUI",
    "OnCollisionEnter2D", "OnCollisionExit2D", "OnCollisionStay2D",
    "OnTriggerEnter2D", "OnTriggerExit2D", "OnTriggerStay2D",
    "OnBecameVisible", "OnBecameInvisible", "OnParticleCollision", "OnMouseDown",
}


_METHOD_RE = re.compile(
    r"^\s*"
    r"(?P<mods>(?:public|private|protected|internal|static|virtual|override|sealed|"
    r"abstract|async|extern|unsafe|new|partial|readonly)\s+)*"
    r"(?:[\w<>\[\],.\?]+\s+)?"                     # optional return type
    r"(?P<name>[A-Za-z_]\w*)\s*(?:<[^>()]*>)?\s*\("
)


_IFACE_IMPL_RE = re.compile(
    r"^\s*[\w<>\[\],.\?]+\s+I[A-Z]\w*\.(?P<name>\w+)\s*(?:<[^>()]*>)?\s*\("
)


def check_method_ordering(path: Path, lines: list[str], result: AuditResult):
    """Method ordering within a class: constructor → Unity lifecycle → [Inject] → interface
    impl → other methods, plus Unity lifecycle in call order (Awake before Start before
    Update …). The README also lists public → protected → private, but the codebase groups
    methods by cohesion rather than visibility tier (and the guide allows "within a group,
    order by what reads most naturally"), so that sub-ordering is intentionally not enforced —
    it produced only noise. Implicit interface impls can't be told from public methods without
    semantic analysis, so only explicit `IFoo.Bar()` impls count as interface methods (a
    deliberate under-flag). Lifecycle names only count inside MonoBehaviour subtypes."""
    CTOR, LIFECYCLE, INJECT, IFACE, METHOD = 1, 2, 3, 4, 5
    names = {CTOR: "constructor", LIFECYCLE: "Unity lifecycle", INJECT: "[Inject] method",
             IFACE: "interface impl", METHOD: "method"}
    type_decl = re.compile(
        r"(?:public|internal|private|protected)?\s*"
        r"(?:abstract\s+|sealed\s+|static\s+|partial\s+|readonly\s+|ref\s+)*"
        r"(?:class|struct|interface|enum|record)\s+(\w+)")
    control = re.compile(r"(if|for|foreach|while|switch|using|lock|fixed|catch|do|return|yield)\b")

    lifecycle_types = _lifecycle_types()
    brace_depth = 0
    in_class = False
    class_brace_depth = 0
    is_mono = False
    class_name = ""
    last_group = 0
    last_life = -1

    # Scan a comment/string-blanked view so braces/parens inside a string can't corrupt depth
    # and a keyword inside a string can't look like a declaration.
    code = _code_view(lines)
    for i, raw in enumerate(code, 1):
        stripped = raw.strip()
        decl = type_decl.match(stripped)
        delta = stripped.count("{") - stripped.count("}")

        if decl:
            in_class = True
            class_name = decl.group(1)
            is_mono = class_name in lifecycle_types
            class_brace_depth = brace_depth
            last_group = 0
            last_life = -1
            brace_depth += delta
            continue

        brace_depth += delta

        if not in_class or brace_depth != class_brace_depth + 1:
            continue
        if "(" not in stripped or control.match(stripped):
            continue

        group = None
        name = None

        iface = _IFACE_IMPL_RE.match(stripped)
        if iface:
            group, name = IFACE, iface.group("name")
        else:
            m = _METHOD_RE.match(stripped)
            if not m:
                continue
            name = m.group("name")
            mods = (m.group("mods") or "").strip()
            is_ctor = name == class_name
            is_life = is_mono and name in LIFECYCLE_NAMES
            if not mods and not is_ctor and not is_life:
                continue  # bare method call or unannotated member — don't guess
            has_inject = i >= 2 and "[Inject]" in code[i - 2]
            if is_ctor:
                group = CTOR
            elif is_life:
                group = LIFECYCLE
            elif has_inject:
                group = INJECT
            else:
                group = METHOD  # public/protected/private/internal — not sub-ordered

        if group == LIFECYCLE and name in LIFECYCLE_ORDER:
            rank = LIFECYCLE_ORDER[name]
            if rank < last_life:
                result.add(Violation(str(path), i, "method-ordering",
                    f"Unity lifecycle '{name}' out of call order"))
            last_life = max(last_life, rank)

        if group < last_group:
            result.add(Violation(str(path), i, "method-ordering",
                f"{names[group]} '{name}' after {names[last_group]}"))
        last_group = max(last_group, group)


_COMPLEXITY_THRESHOLD = 15  # SonarSource's recommended default; project.json may set another


_CC_NEST_KW = re.compile(r"^(if|for|foreach|while|switch|catch|do)\b")


_CC_FLAT_KW = re.compile(r"^\}?\s*(else\s+if|else|finally)\b")


_CC_BOOL_OP = re.compile(r"&&|\|\|")


_CC_CONTROL = re.compile(
    r"^\s*(if|else|for|foreach|while|switch|using|lock|fixed|catch|do|return|yield|throw)\b")


def _cognitive_score(body: list[str]) -> int:
    """Approximate SonarSource Cognitive Complexity for a method's (code-view) body lines:
    +1 for each flow break (if/for/foreach/while/switch/catch/do), plus the current nesting
    depth for nested ones; +1 (no nesting term) for else/else-if/finally; +1 per &&/|| token.
    Nesting is tracked via the brace stack, relying on the repo's enforced Allman braces.
    Not scored (approximation, no AST): ternaries, lambda nesting, recursion."""
    score = nesting = pending = 0
    stack: list[bool] = []
    for line in body:
        s = line.strip()
        if _CC_FLAT_KW.match(s):
            score += 1
            pending += 1
        elif _CC_NEST_KW.match(s):
            score += 1 + nesting
            pending += 1
        score += len(_CC_BOOL_OP.findall(s))
        for ch in s:
            if ch == "{":
                stack.append(pending > 0)
                if pending > 0:
                    nesting += 1
                    pending -= 1
            elif ch == "}":
                if stack and stack.pop():
                    nesting = max(0, nesting - 1)
    return score


def _method_complexities(lines: list[str]):
    """Yield (name, line_no, score) for each braced method body in the file."""
    code = _code_view(lines)
    type_decl = re.compile(
        r"(?:public|internal|private|protected)?\s*"
        r"(?:abstract\s+|sealed\s+|static\s+|partial\s+|readonly\s+|ref\s+)*"
        r"(?:class|struct|interface|enum|record)\s+(\w+)")
    n = len(code)
    out = []
    i = 0
    in_class = False
    class_depth = 0
    brace = 0
    while i < n:
        s = code[i].strip()
        if type_decl.match(s):
            in_class = True
            class_depth = brace
            brace += s.count("{") - s.count("}")
            i += 1
            continue

        sig = None
        if in_class and brace == class_depth + 1 and "(" in s and not _CC_CONTROL.match(s):
            iface = _IFACE_IMPL_RE.match(s)
            if iface:
                sig = iface
            else:
                method = _METHOD_RE.match(s)
                # require a real modifier so calls/initialisers aren't mistaken for declarations
                if method and (method.group("mods") or "").strip():
                    sig = method
        if sig is not None:
            depth = 0
            started = False
            body: list[str] = []
            j = i
            while j < n:
                ls = code[j].strip()
                if not started and "=>" in ls and ls.rstrip().endswith(";"):
                    break  # expression-bodied — no braced body to score
                for ch in ls:
                    if ch == "{":
                        depth += 1
                        started = True
                    elif ch == "}":
                        depth -= 1
                if started and j > i:
                    body.append(code[j])
                if started and depth == 0:
                    break
                j += 1
            if started:
                out.append((sig.group("name"), i + 1, _cognitive_score(body)))
                brace = class_depth + 1
                i = j + 1
                continue

        brace += s.count("{") - s.count("}")
        if brace <= class_depth:
            in_class = False
        i += 1
    return out


def check_cognitive_complexity(path: Path, lines: list[str], result: AuditResult):
    """Flag methods whose approximate cognitive complexity is high enough to hurt readability."""
    for name, line, score in _method_complexities(lines):
        if score > _COMPLEXITY_THRESHOLD:
            result.add(Violation(str(path), line, "cognitive-complexity",
                f"method '{name}' is hard to read (cognitive complexity ~{score} > {_COMPLEXITY_THRESHOLD})"))


def _build_parent_map() -> dict[str, str]:
    """Map each declared class/struct to its first base type (one file-walk, shared by callers)."""
    parent_map: dict[str, str] = {}
    for path in cs_files(SOURCE_ROOT):
        for line in read_lines(path):
            m = re.match(
                r"\s*(?:public|internal)\s+(?:sealed\s+|abstract\s+|partial\s+)*"
                r"(?:class|struct)\s+(\w+)\s*(?:<[^>]*>)?\s*:\s*(\w+)",
                line,
            )
            if m and m.group(1) != m.group(2):
                parent_map[m.group(1)] = m.group(2)
    return parent_map


_PARENT_MAP: dict[str, str] | None = None


def _subtypes_of(bases: set[str]) -> set[str]:
    """All declared types transitively deriving from any of `bases`."""
    global _PARENT_MAP
    if _PARENT_MAP is None:
        _PARENT_MAP = _build_parent_map()
    result = set()
    for cls in _PARENT_MAP:
        cur, seen = cls, {cls}
        while cur in _PARENT_MAP:
            cur = _PARENT_MAP[cur]
            if cur in seen:
                break
            seen.add(cur)
        if cur in bases:
            result.add(cls)
    return result


_LIFECYCLE_TYPES: set[str] | None = None


def _lifecycle_types() -> set[str]:
    """Types that actually own the Unity message lifecycle (Awake/Start/Update/…). Excludes
    Editor/PropertyDrawer, whose OnGUI/OnInspectorGUI overrides are not lifecycle callbacks."""
    global _LIFECYCLE_TYPES
    if _LIFECYCLE_TYPES is None:
        _LIFECYCLE_TYPES = _subtypes_of({"MonoBehaviour", "ScriptableObject", "LifetimeScope"})
    return _LIFECYCLE_TYPES


def _blank(text: str, blank_strings: bool) -> str:
    """Blank out comment bodies (always) and string/char literals (when `blank_strings`),
    replacing each consumed char with a space but PRESERVING newlines and total length so the
    result splits back into the same lines at the same offsets. Strings are always parsed (so a
    `//` inside one is never mistaken for a comment); they are only blanked when asked. Handles
    //, /* */, "", verbatim @"", interpolated $"", and '' with their escape forms."""
    out: list[str] = []
    i, n = 0, len(text)

    def blank(ch: str) -> str:
        return "\n" if ch == "\n" else " "

    while i < n:
        two = text[i:i + 2]
        if two == "//":
            while i < n and text[i] != "\n":
                out.append(" ")
                i += 1
        elif two == "/*":
            while i < n and text[i:i + 2] != "*/":
                out.append(blank(text[i]))
                i += 1
            for _ in range(min(2, n - i)):
                out.append(" ")
                i += 1
        elif text[i] == '"' or two in ("@\"", "$\"") or text[i:i + 3] in ("$@\"", "@$\""):
            verbatim = False
            while text[i] in "@$":
                verbatim = verbatim or text[i] == "@"
                out.append(text[i] if not blank_strings else " ")
                i += 1
            out.append(text[i] if not blank_strings else " ")  # opening quote
            i += 1
            while i < n:
                ch = text[i]
                if verbatim and ch == '"' and text[i:i + 2] == '""':
                    out.append('""' if not blank_strings else "  ")
                    i += 2
                    continue
                if not verbatim and ch == "\\":
                    out.append(text[i:i + 2] if not blank_strings else "  ")
                    i += 2
                    continue
                out.append(ch if not blank_strings else blank(ch))
                i += 1
                if ch == '"':
                    break
        elif text[i] == "'":
            out.append(text[i] if not blank_strings else " ")
            i += 1
            while i < n:
                ch = text[i]
                if ch == "\\":
                    out.append(text[i:i + 2] if not blank_strings else "  ")
                    i += 2
                    continue
                out.append(ch if not blank_strings else " ")
                i += 1
                if ch == "'":
                    break
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


def _code_view(lines: list[str]) -> list[str]:
    """`lines` with comments and string/char literals blanked — same line count and offsets.
    Feed this to structural checks (braces, ordering) so a brace/keyword inside a string or
    comment can never false-match."""
    return _blank("".join(lines), blank_strings=True).splitlines(keepends=True)


def check_clone_ignored(path: Path, lines: list[str], result: AuditResult):
    """jscpd skips what follows this text wherever it stands, also in a string and without an end."""
    for i, line in enumerate(lines, 1):
        if "jscpd:ignore" in line.lower():
            result.add(Violation(str(path), i, "clone-ignored", "switches off the look for copied code; remove it"))


RULES = {
    "namespace": check_namespace,
    "braces": check_braces_required,
    "member-ordering": check_member_ordering,
    "method-ordering": check_method_ordering,
    "cognitive-complexity": check_cognitive_complexity,
    "clone-ignored": check_clone_ignored,
}


def run_audit(file_filter: str | None = None) -> AuditResult:
    result = AuditResult()
    # Separator-agnostic: the pre-commit hook passes git's forward-slash paths.
    needle = file_filter.replace("\\", "/") if file_filter else None
    for path in cs_files(SOURCE_ROOT):
        if needle and needle not in str(path).replace("\\", "/"):
            continue
        result.scanned += 1
        lines = read_lines(path)
        for check in RULES.values():
            check(path, lines, result)
    return result


def main():
    parser = argparse.ArgumentParser(description="C# style audit")
    parser.add_argument("--file", type=str, default=None, help="Audit only files whose path contains this")
    args = parser.parse_args()

    settings.count(__file__)
    configure(settings.load(), settings.project_root())
    if not PROJECT["namespace"]:
        print("Namespaces are not checked: no 'namespace' in this project's project.json.")
    result = run_audit(args.file)

    # A filter that matches nothing must not pass: that would report success on a file never read.
    if result.scanned == 0:
        print(f"'{args.file}' matched no .cs file under {SOURCE_ROOT}; nothing was audited.", file=sys.stderr)
        sys.exit(2)

    if not result.violations:
        print(f"✅  No violations ({result.scanned} file(s) audited)")
        return

    for v in sorted(result.violations, key=lambda v: (v.file, v.line)):
        print(settings.plain(f"  {os.path.relpath(v.file, SOURCE_ROOT)}:{v.line}  ({v.rule}) {v.message}"))
    print(f"\n{len(result.violations)} violation(s)")
    sys.exit(1)


if __name__ == "__main__":
    main()
