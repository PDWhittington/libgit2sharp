#!/usr/bin/env python3
"""Migrate NativeMethods declarations that use StrictUtf8Marshaler to #if NETFRAMEWORK / #else."""

import re
from pathlib import Path

NATIVE_METHODS = Path(__file__).resolve().parents[1] / "LibGit2Sharp" / "Core" / "NativeMethods.cs"

MARSHAL_AS_STRICT_UTF8 = re.compile(
    r"\[MarshalAs\(\s*"
    r"UnmanagedType\.CustomMarshaler,\s*"
    r"MarshalCookie = UniqueId\.UniqueIdentifier,\s*"
    r"MarshalTypeRef = typeof\(StrictUtf8Marshaler\)\s*"
    r"\)\]\s*",
    re.MULTILINE,
)

DLLIMPORT = re.compile(r"\[DllImport\((.*?)\)\]", re.DOTALL)


def dllimport_to_libraryimport(match: re.Match) -> str:
    content = match.group(1)
    entry = re.search(r'EntryPoint\s*=\s*"([^"]+)"', content)
    if entry:
        return (
            f'[LibraryImport(libgit2, EntryPoint = "{entry.group(1)}")]\n'
            f"        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]"
        )
    return (
        "[LibraryImport(libgit2)]\n"
        "        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]"
    )


def transform_else_block(block: str) -> str:
    result = DLLIMPORT.sub(dllimport_to_libraryimport, block)
    result = result.replace("internal static extern unsafe", "internal static unsafe partial")
    result = result.replace("internal static extern ", "internal static partial ")
    result = MARSHAL_AS_STRICT_UTF8.sub(
        "[MarshalUsing(typeof(StrictUtf8Marshaller))] ", result
    )
    return result


def is_already_migrated(block: str) -> bool:
    return "MarshalUsing(typeof(StrictUtf8Marshaller))" in block


def find_method_end(lines: list[str], start: int) -> int:
    depth = 0
    for i in range(start, len(lines)):
        for ch in lines[i]:
            if ch == "(":
                depth += 1
            elif ch == ")":
                depth -= 1
        if depth == 0 and ");" in lines[i]:
            return i
    raise ValueError(f"Could not find end of method starting at line {start + 1}")


def preceding_is_if_netframework(lines: list[str], start: int) -> bool:
    i = start - 1
    while i >= 0 and lines[i].strip() == "":
        i -= 1
    return i >= 0 and lines[i].strip().startswith("#if NETFRAMEWORK")


def block_starts_at(lines: list[str], i: int) -> int | None:
    line = lines[i]
    if re.match(r"\s*//[Tt]odo", line):
        j = i + 1
        while j < len(lines) and lines[j].strip() == "":
            j += 1
        if j < len(lines) and "[DllImport" in lines[j]:
            return i
        return None
    if "[DllImport(libgit2" in line or (
        line.strip() == "[DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]"
    ):
        if preceding_is_if_netframework(lines, i):
            return None
        return i
    return None


def migrate(content: str) -> str:
    lines = content.splitlines(keepends=True)
    out: list[str] = []
    i = 0
    migrated = 0
    skipped = 0

    while i < len(lines):
        start = block_starts_at(lines, i)
        if start is None:
            out.append(lines[i])
            i += 1
            continue

        dll_line = start
        if re.match(r"\s*//[Tt]odo", lines[start], re.I):
            dll_line = start + 1
            while dll_line < len(lines) and lines[dll_line].strip() == "":
                dll_line += 1

        if dll_line >= len(lines) or "[DllImport" not in lines[dll_line]:
            out.append(lines[i])
            i += 1
            continue

        sig_line = dll_line
        while sig_line < len(lines) and "internal static" not in lines[sig_line]:
            sig_line += 1
        if sig_line >= len(lines):
            out.append(lines[i])
            i += 1
            continue

        try:
            end = find_method_end(lines, sig_line)
        except ValueError:
            out.append(lines[i])
            i += 1
            continue

        block = "".join(lines[start : end + 1])
        if "StrictUtf8Marshaler" not in block:
            out.append(lines[i])
            i += 1
            continue

        if is_already_migrated(block):
            skipped += 1
            out.extend(lines[start : end + 1])
            i = end + 1
            continue

        framework_block = re.sub(r"^\s*//[Tt]odo.*\n", "", block, flags=re.I | re.MULTILINE)
        else_block = transform_else_block(framework_block)

        out.append("#if NETFRAMEWORK\n")
        out.append(framework_block)
        if not framework_block.endswith("\n"):
            out.append("\n")
        out.append("#else\n\n")
        out.append(else_block)
        if not else_block.endswith("\n"):
            out.append("\n")
        out.append("#endif\n\n")

        migrated += 1
        i = end + 1

    print(f"Migrated {migrated} method(s), skipped {skipped} already migrated.")
    return "".join(out)


def main() -> None:
    original = NATIVE_METHODS.read_text()
    updated = migrate(original)
    NATIVE_METHODS.write_text(updated)


if __name__ == "__main__":
    main()