#!/usr/bin/env python3
"""Check that every identifier the agent skill names exists (stdlib only).

Collects PascalCase identifiers from the backticked spans and fenced code blocks
(C#, Razor or unlabeled) of skills/cronscheduler/**/*.md (or --skill <dir>). Each
one must appear as a whole word in the source files under src/ or test/, or be
listed in build/skill-external-identifiers.txt. In a dotted reference A.B where A
is a type declared under src/, B must also appear in a file that declares A.
"""
import argparse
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
CODE_LABELS = ("", "csharp", "cs", "c#", "razor", "cshtml")
STRING_START = re.compile(r'(?P<prefix>\$+@|@\$+|\$+|@)?(?P<quote>"{3,}|")')
CHAR_OR_COMMENT = re.compile(r"'(?:\\.|[^'\\\n])'|//[^\n]*|/\*[\s\S]*?\*/")
# A.B; a lookahead so that every pair of a longer chain is seen.
DOTTED = re.compile(r"(?<![A-Za-z0-9_])(?=([A-Za-z_]\w*)\??\.([A-Za-z_]\w*))")
FILE_SUFFIXES = {"cs", "csproj", "cshtml", "razor", "js", "json", "md", "html", "xml", "yml", "yaml"}
DECLARATION = re.compile(r"\b(?:class|interface|record(?:\s+(?:class|struct))?|struct|enum)\s+([A-Z]\w*)")


def is_pascal(word):
    """PascalCase types and members; skips camelCase names and all-caps words."""
    return word[0].isupper() and any(c.islower() for c in word)


def scan_code(code, i, out, hole):
    """Appends the code from i to out without comments and literals.

    With hole=True it stops after the "}" that closes an interpolation hole, or at
    its format specifier, and returns the next position.
    """
    depth = ternaries = 0
    while i < len(code):
        skipped = CHAR_OR_COMMENT.match(code, i)
        if skipped:
            out.append(" ")
            i = skipped.end()
            continue
        string = STRING_START.match(code, i)
        if string:
            i = scan_string(code, string, out)
            continue
        c = code[i]
        if hole:
            if c in "([{":
                depth += 1
            elif c in ")]}":
                if c == "}" and depth == 0:
                    return i + 1
                depth -= 1
            elif depth == 0:
                if code.startswith(("??", "::"), i):
                    out.append(code[i:i + 2])
                    i += 2
                    continue
                if c == "?" and not code.startswith(("?.", "?["), i):
                    ternaries += 1
                elif c == ":":
                    if not ternaries:  # format specifier: its text is not code
                        end = code.find("}", i)
                        return len(code) if end < 0 else end + 1
                    ternaries -= 1
        out.append(c)
        i += 1
    return i


def scan_string(code, start, out):
    """Skips the literal at start, keeping the code of interpolation holes."""
    prefix, quote = start.group("prefix") or "", start.group("quote")
    verbatim = "@" in prefix
    if verbatim:
        quote = '"'
    dollars, raw = prefix.count("$"), len(quote) >= 3
    out.append(" ")
    i = start.start("quote") + len(quote)
    while i < len(code):
        c = code[i]
        if c == '"':
            if verbatim and code.startswith('""', i):
                i += 2
                continue
            if code.startswith(quote, i):
                return i + len(quote)
        elif c == "\\" and not (raw or verbatim):
            i += 2
            continue
        elif c == "\n" and not (raw or verbatim):
            return i
        elif c == "{" and dollars:
            run = len(code) - i - len(code[i:].lstrip("{")) if raw else 1
            if not raw and code.startswith("{{", i):
                i += 2
                continue
            if not raw or run >= dollars:
                i = scan_code(code, i + run, out, True)
                out.append(" ")
                if raw:  # the rest of the closing braces
                    i += len(code[i:i + dollars - 1]) - len(code[i:i + dollars - 1].lstrip("}"))
                continue
            i += run
            continue
        i += 1
    return i


def strip_csharp(code):
    """Removes comments and literals, keeping the holes of interpolated strings."""
    out = []
    scan_code(code, 0, out, False)
    return "".join(out)


def split_markdown(text):
    """Returns (prose lines, code blocks) as lists of (line number, text)."""
    prose, blocks, block = [], [], []
    fence, csharp, start = None, False, 0
    for number, line in enumerate(text.splitlines(), 1):
        match = FENCE.match(line)
        if fence is None:
            if match:
                fence, csharp, start, block = match.group(1), match.group(2).lower() in CODE_LABELS, number + 1, []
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


def dotted_references(text):
    """Yields (type, member, position) for every A.B in the text."""
    for match in DOTTED.finditer(text):
        if match.group(2) not in FILE_SUFFIXES:
            yield match.group(1), match.group(2), match.start()


def skill_references(path):
    """Yields (type or None, identifier, line number) for one markdown file."""
    prose, blocks = split_markdown(path.read_text(encoding="utf-8"))
    for span in SPAN.finditer(prose):
        line = prose.count("\n", 0, span.start()) + 1
        for word in WORD.findall(span.group(2)):
            if is_pascal(word):
                yield None, word, line
        for owner, member, _ in dotted_references(span.group(2)):
            yield owner, member, line
    for start, code in blocks:
        stripped = strip_csharp(code)

        def line_of(pattern):
            # first line of the block that holds the pattern
            offset = re.search(pattern, code)
            return start + (code.count("\n", 0, offset.start()) if offset else 0)

        for word in WORD.findall(stripped):
            if is_pascal(word):
                yield None, word, line_of(r"\b%s\b" % word)
        for owner, member, _ in dotted_references(stripped):
            yield owner, member, line_of(r"\b%s\s*\??\.\s*%s\b" % (owner, member))


def type_words():
    """Maps each type declared under src/ to the words of the files that declare it."""
    types = {}
    for folder, dirs, files in os.walk(ROOT / "src"):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
        for name in files:
            if name.endswith(".cs"):
                with open(os.path.join(folder, name), encoding="utf-8-sig", errors="replace") as fh:
                    text = fh.read()
                words = set(WORD.findall(text))
                for declared in DECLARATION.findall(strip_csharp(text)):
                    types.setdefault(declared, set()).update(words)
    return types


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
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--skill", type=Path, default=SKILL, help="skill folder to check (default: skills/cronscheduler)")
    skill = parser.parse_args().skill.resolve()
    files = sorted(skill.rglob("*.md"))
    known = source_words()
    if not files or not known:
        print("error: no skill markdown or no source files found under %s" % ROOT, file=sys.stderr)
        return 2
    allowed = allowed_words()
    known |= allowed
    types = type_words()

    checked, missing = set(), {}
    for path in files:
        shown = (path.relative_to(ROOT) if ROOT in path.parents else path).as_posix()
        for owner, word, line in skill_references(path):
            if owner is None:
                checked.add(word)
                if word not in known:
                    missing.setdefault(word, "%s:%d" % (shown, line))
            elif owner in types and word not in types[owner] and word not in allowed:
                missing.setdefault("%s.%s" % (owner, word), "%s:%d" % (shown, line))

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
