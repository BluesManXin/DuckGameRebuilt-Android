import os
import re
import shutil
from pathlib import Path

SRC = Path(r"D:\DuckGame\SDL3-src\android-project\app\src\main\java\org\libsdl\app")
OUT = Path(r"D:\DuckGame\build\sdl3-java-src\org\libsdl\app")

if OUT.exists():
    shutil.rmtree(OUT)
OUT.mkdir(parents=True)

DECL = re.compile(r"^(?:public\s+)?(?:final\s+|abstract\s+)?(?:class|interface|enum)\s+(\w+)")


def strip_comments_strings(text: str) -> str:
    out = []
    i = 0
    n = len(text)
    state = "code"
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if state == "code":
            if c == "/" and nxt == "/":
                state = "line"
                out.append("  ")
                i += 2
                continue
            if c == "/" and nxt == "*":
                state = "block"
                out.append("  ")
                i += 2
                continue
            if c == '"':
                state = "string"
                out.append(" ")
                i += 1
                continue
            if c == "'":
                state = "char"
                out.append(" ")
                i += 1
                continue
            out.append(c)
            i += 1
        elif state == "line":
            if c == "\n":
                state = "code"
                out.append("\n")
            else:
                out.append(" ")
            i += 1
        elif state == "block":
            if c == "*" and nxt == "/":
                state = "code"
                out.append("  ")
                i += 2
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
        elif state in ("string", "char"):
            if c == "\\":
                out.append("  ")
                i += 2
            elif (state == "string" and c == '"') or (state == "char" and c == "'"):
                state = "code"
                out.append(" ")
                i += 1
            else:
                out.append("\n" if c == "\n" else " ")
                i += 1
    return "".join(out)


def find_block_end(clean: str, brace_pos: int) -> int:
    depth = 0
    for i in range(brace_pos, len(clean)):
        if clean[i] == "{":
            depth += 1
        elif clean[i] == "}":
            depth -= 1
            if depth == 0:
                return i + 1
    raise ValueError("unbalanced braces")


for path in sorted(SRC.glob("*.java")):
    text = path.read_text(encoding="utf-8-sig")
    lines = text.splitlines(keepends=True)
    clean_lines = strip_comments_strings(text).splitlines(keepends=True)
    # offsets per line
    offsets = [0]
    for ln in clean_lines:
        offsets.append(offsets[-1] + len(ln))
    clean = "".join(clean_lines)

    decls = []
    for idx, ln in enumerate(lines):
        m = DECL.match(ln)
        if not m:
            continue
        name = m.group(1)
        brace = clean.find("{", offsets[idx])
        end_char = find_block_end(clean, brace)
        end = clean.count("\n", 0, end_char) + 1
        decls.append((idx, end, name, ln.startswith("public ")))

    if len(decls) <= 1:
        out = text
        if out.startswith("\ufeff"):
            out = out[1:]
        decl = DECL.match(lines[0]) if lines else None
        if decl is None:
            # find declaration line and add public
            for i, ln in enumerate(lines):
                if DECL.match(ln) and not ln.startswith("public "):
                    lines[i] = "public " + ln
                    break
            out = "".join(lines)
        else:
            out = "public " + out
        (OUT / path.name).write_text(out, encoding="utf-8", newline="")
        continue

    # split all top-level declarations into their own files, keep imports/header in each
    header_end = min(d[0] for d in decls)
    header = "".join(lines[:header_end])
    if header.startswith("\ufeff"):
        header = header[1:]
    # keep package + imports only (drop license comments for helper files is fine but keep simple)
    imports = [ln for ln in header.splitlines(keepends=True)
               if ln.startswith("import ") or ln.startswith("package ")]
    imports_txt = "".join(imports)
    if not imports_txt.endswith("\n"):
        imports_txt += "\n"

    # keep a skeleton original containing only the first/main class
    first_idx, first_end, first_name, first_public = decls[0]
    main_block = "".join(lines[first_idx:first_end])
    if not main_block.startswith("public "):
        main_block = "public " + main_block
    # include header up to first declaration for main
    main_text = header + main_block + "\n"
    (OUT / path.name).write_text(main_text, encoding="utf-8", newline="")

    for idx, end, name, is_public in decls[1:]:
        block = "".join(lines[idx:end])
        if not block.startswith("public "):
            block = "public " + block
        helper = imports_txt + "\n" + block + "\n"
        (OUT / f"{name}.java").write_text(helper, encoding="utf-8", newline="")

print("done")
