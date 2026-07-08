#!/usr/bin/env python3
"""Migrate NativeMethods custom marshaler declarations for net8 LibraryImport."""

import re
from pathlib import Path

NATIVE_METHODS = Path(__file__).resolve().parents[1] / "LibGit2Sharp" / "Core" / "NativeMethods.cs"

MARSHALER_MAP = {
    "StrictUtf8Marshaler": "StrictUtf8Marshaller",
    "StrictFilePathMarshaler": "StrictFilePathMarshaller",
    "LaxUtf8NoCleanupMarshaler": "LaxUtf8NoCleanupMarshaller",
    "LaxFilePathNoCleanupMarshaler": "LaxFilePathNoCleanupMarshaller",
}

MARSHAL_AS_CUSTOM = re.compile(
    r"\[return:\s*MarshalAs\(\s*"
    r"UnmanagedType\.CustomMarshaler,\s*"
    r"MarshalCookie = UniqueId\.UniqueIdentifier,\s*"
    r"MarshalTypeRef = typeof\((\w+)\)\s*"
    r"\)\]\s*",
    re.MULTILINE,
)

MARSHAL_AS_CUSTOM_PARAM = re.compile(
    r"\[MarshalAs\(\s*"
    r"UnmanagedType\.CustomMarshaler,\s*"
    r"MarshalCookie = UniqueId\.UniqueIdentifier,\s*"
    r"MarshalTypeRef = typeof\((\w+)\)\s*"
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


def replace_custom_marshal_as(text: str) -> str:
    def return_replacer(match: re.Match) -> str:
        old = match.group(1)
        new = MARSHALER_MAP.get(old, old)
        return f"[return: MarshalUsing(typeof({new}))] "

    def param_replacer(match: re.Match) -> str:
        old = match.group(1)
        new = MARSHALER_MAP.get(old, old)
        return f"[MarshalUsing(typeof({new}))] "

    text = MARSHAL_AS_CUSTOM.sub(return_replacer, text)
    text = MARSHAL_AS_CUSTOM_PARAM.sub(param_replacer, text)
    return text


def transform_else_block(block: str) -> str:
    result = DLLIMPORT.sub(dllimport_to_libraryimport, block)
    result = result.replace("internal static extern unsafe", "internal static unsafe partial")
    result = result.replace("internal static extern ", "internal static partial ")
    return replace_custom_marshal_as(result)


def has_custom_marshaler(block: str) -> bool:
    return "MarshalTypeRef = typeof(" in block and any(
        m in block for m in MARSHALER_MAP
    )


def is_already_migrated_else(block: str) -> bool:
    if "MarshalTypeRef = typeof(" in block:
        return False
    return any(f"MarshalUsing(typeof({v}))" in block for v in MARSHALER_MAP.values())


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


def fix_existing_if_blocks(content: str) -> tuple[str, int]:
    """Fix #else branches that still use DllImport or MarshalAs custom marshalers."""
    pattern = re.compile(
        r"(#if NETFRAMEWORK.*?)(#else\s*)(.*?)(#endif)",
        re.DOTALL,
    )
    fixed = 0

    def replacer(match: re.Match) -> str:
        nonlocal fixed
        framework = match.group(1)
        else_kw = match.group(2)
        else_block = match.group(3)
        endif = match.group(4)

        if not has_custom_marshaler(framework + else_block):
            return match.group(0)

        if "[DllImport" in else_block or "MarshalTypeRef = typeof(" in else_block:
            new_else = transform_else_block(else_block)
            if new_else != else_block:
                fixed += 1
            return framework + else_kw + new_else + endif

        return match.group(0)

    return pattern.sub(replacer, content), fixed


def migrate_new_blocks(content: str) -> tuple[str, int]:
    lines = content.splitlines(keepends=True)
    out: list[str] = []
    i = 0
    migrated = 0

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
        if not has_custom_marshaler(block):
            out.append(lines[i])
            i += 1
            continue

        if is_already_migrated_else(block):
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

    return "".join(out), migrated


def main() -> None:
    original = NATIVE_METHODS.read_text()
    updated, fixed_blocks = fix_existing_if_blocks(original)
    updated, migrated = migrate_new_blocks(updated)
    NATIVE_METHODS.write_text(updated)
    print(f"Fixed {fixed_blocks} existing #else block(s), migrated {migrated} new method(s).")


if __name__ == "__main__":
    main()