#!/usr/bin/env python3
"""Check that every identifier the agent skill names exists (stdlib only).

Collects PascalCase identifiers from the backticked spans and fenced C# blocks of
skills/cronscheduler/**/*.md. Each one must appear as a whole word in the source
files under src/ or test/, or be listed in build/skill-external-identifiers.txt.
"""
import os
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SKILL = ROOT / "skills" / "cronscheduler"
ALLOW = ROOT / "build" / "skill-external-identifiers.txt"
SOURCE_DIRS = ("src", "test")
SOURCE_SUFFIXES = {".cs", ".csproj", ".js", ".json", ".html"}
SKIP_DIRS = {"bin", "obj", "lib", "node_modules", "TestResults"}

WORD = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")
FENCE = re.compile(r"^\s*(`{3,}|~{3,})\s*([^\s`]*)")
SPAN = re.compile(r"(?<!`)(`+)(?!`)((?:(?!\n\s*\n).)+?)(?<!`)\1(?!`)", re.S)
CSHARP_NOISE = re.compile(
    r'(?P<raw>\$*"""[\s\S]*?""")'
    r'|(?P<verbatim>(?:\$@|@\$|@)"(?:[^"]|"")*")'
    r'|(?P<string>\$?"(?:\\.|[^"\\\n])*")'
    r"|(?P<char>'(?:\\.|[^'\\\n])')"
    r"|(?P<comment>//[^\n]*|/\*[\s\S]*?\*/)")


def is_pascal(word):
    """PascalCase types and members; skips camelCase names and all-caps words."""
    return word[0].isupper() and any(c.islower() for c in word)


def strip_csharp(code):
    """Removes comments and literals, keeping the holes of interpolated strings."""
    def repl(match):
        text = match.group(0)
        if match.lastgroup in ("raw", "verbatim", "string") and "$" in text.split('"', 1)[0]:
            return " " + " ".join(re.findall(r"(?<!\{)\{([^{}:]+)", text)) + " "
        return " "
    return CSHARP_NOISE.sub(repl, code)


def split_markdown(text):
    """Returns (prose lines, C# blocks) as lists of (line number, text)."""
    prose, blocks, block = [], [], []
    fence, csharp, start = None, False, 0
    for number, line in enumerate(text.splitlines(), 1):
        match = FENCE.match(line)
        if fence is None:
            if match:
                fence, csharp, start, block = match.group(1), match.group(2).lower() in ("csharp", "cs", "c#"), number + 1, []
                prose.append("")
            else:
                prose.append(line)
            continue
        if match and match.group(1).startswith(fence) and not match.group(2):
            if csharp:
                blocks.append((start, "\n".join(block)))
            fence = None
        else:
            block.append(line)
        prose.append("")
    if fence is not None and csharp:
        blocks.append((start, "\n".join(block)))
    return "\n".join(prose), blocks


def skill_identifiers(path):
    """Yields (identifier, line number) for one markdown file."""
    prose, blocks = split_markdown(path.read_text(encoding="utf-8"))
    for span in SPAN.finditer(prose):
        line = prose.count("\n", 0, span.start()) + 1
        for word in WORD.findall(span.group(2)):
            if is_pascal(word):
                yield word, line
    for start, code in blocks:
        for word in WORD.findall(strip_csharp(code)):
            if is_pascal(word):
                # first line of the block that holds the word
                offset = re.search(r"\b%s\b" % word, code)
                yield word, start + (code.count("\n", 0, offset.start()) if offset else 0)


def source_words():
    words = set()
    for top in SOURCE_DIRS:
        for folder, dirs, files in os.walk(ROOT / top):
            dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
            for name in files:
                if os.path.splitext(name)[1] in SOURCE_SUFFIXES:
                    with open(os.path.join(folder, name), encoding="utf-8-sig", errors="replace") as fh:
                        words.update(WORD.findall(fh.read()))
    return words


def allowed_words():
    """Reads "Identifier OwningPackage" lines; blank lines and # comments are ignored."""
    words = set()
    for number, line in enumerate(ALLOW.read_text(encoding="utf-8").splitlines(), 1):
        parts = line.split("#", 1)[0].split()
        if not parts:
            continue
        if len(parts) != 2:
            sys.exit("error: %s:%d: expected 'Identifier OwningPackage'" % (ALLOW.name, number))
        words.add(parts[0])
    return words


def main():
    files = sorted(SKILL.rglob("*.md"))
    known = source_words()
    if not files or not known:
        print("error: no skill markdown or no source files found under %s" % ROOT, file=sys.stderr)
        return 2
    known |= allowed_words()

    checked, missing = set(), {}
    for path in files:
        for word, line in skill_identifiers(path):
            checked.add(word)
            if word not in known:
                missing.setdefault(word, "%s:%d" % (path.relative_to(ROOT).as_posix(), line))

    if not checked:
        print("error: no identifiers found in the skill", file=sys.stderr)
        return 2
    if missing:
        print("error: identifiers named by the skill but not found in src/, test/ or %s:" % ALLOW.name, file=sys.stderr)
        for word in sorted(missing):
            print("  %s (%s)" % (word, missing[word]), file=sys.stderr)
        return 1
    print("OK: %d identifiers from %d skill files exist" % (len(checked), len(files)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
