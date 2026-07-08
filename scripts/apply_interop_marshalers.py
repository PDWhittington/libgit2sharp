#!/usr/bin/env python3
"""Add MarshalUsing attributes for interop structure marshallers in NativeMethods #else blocks."""

import re
from pathlib import Path

NATIVE_METHODS = Path(__file__).resolve().parents[1] / "LibGit2Sharp" / "Core" / "NativeMethods.cs"

TYPE_TO_MARSHALLER = {
    "GitCheckoutOpts": "GitCheckoutOptsMarshaller",
    "GitCherryPickOptions": "GitCherryPickOptionsMarshaller",
    "GitCloneOptions": "GitCloneOptionsMarshaller",
    "GitDescribeFormatOptions": "GitDescribeFormatOptionsMarshaller",
    "GitDescribeOptions": "GitDescribeOptionsMarshaller",
    "GitDiffFindOptions": "GitDiffFindOptionsMarshaller",
    "GitDiffOptions": "GitDiffOptionsMarshaller",
    "GitFetchOptions": "GitFetchOptionsMarshaller",
    "GitMergeOpts": "GitMergeOptsMarshaller",
    "GitOid": "GitOidMarshaller",
    "GitProxyOptions": "GitProxyOptionsMarshaller",
    "GitPushOptions": "GitPushOptionsMarshaller",
    "GitRebaseOptions": "GitRebaseOptionsMarshaller",
    "GitRemoteCallbacks": "GitRemoteCallbacksMarshaller",
    "GitRepositoryInitOptions": "GitRepositoryInitOptionsMarshaller",
    "GitRevertOpts": "GitRevertOptsMarshaller",
    "GitStashApplyOpts": "GitStashApplyOptsMarshaller",
    "GitStatusOptions": "GitStatusOptionsMarshaller",
    "GitBuf": "GitBufMarshaller",
    "git_worktree_add_options": "GitWorktreeAddOptionsMarshaller",
    "git_worktree_prune_options": "GitWorktreePruneOptionsMarshaller",
}


def decorate_parameter_line(line: str) -> str:
    if "MarshalUsing(typeof(" in line:
        return line
    if "LibraryImport" in line or "UnmanagedCallConv" in line or "internal static" in line and "(" in line and ")" in line and "partial" in line and line.strip().endswith(");"):
        # single-line method - handled below via parameter patterns inside parens
        pass

    for type_name, marshaller in sorted(TYPE_TO_MARSHALLER.items(), key=lambda x: -len(x[0])):
        if not re.search(rf"\b{re.escape(type_name)}\b", line):
            continue

        attr = f"[MarshalUsing(typeof({marshaller}))] "

        # Already has attribute on this line
        if attr.strip() in line:
            return line

        # [In] Type or [In] Type[]
        line = re.sub(
            rf"\[In\]\s+(?!\[MarshalUsing)({re.escape(type_name)}\b)",
            rf"[In] {attr}\1",
            line,
            count=1,
        )
        if attr in line:
            return line

        # out/ref Type
        line = re.sub(
            rf"\b(out|ref)\s+(?!\[MarshalUsing)({re.escape(type_name)}\b)",
            rf"\1 {attr}\2",
            line,
            count=1,
        )
        if attr in line:
            return line

        # bare Type param (start of line whitespace then type)
        line = re.sub(
            rf"^(\s+)({re.escape(type_name)}\b)",
            rf"\1{attr}\2",
            line,
            count=1,
        )
        return line

    return line


def process(content: str) -> str:
    lines = content.splitlines(keepends=True)
    out: list[str] = []
    in_else = False

    for line in lines:
        stripped = line.strip()
        if stripped.startswith("#if NETFRAMEWORK"):
            in_else = False
        elif stripped == "#else":
            in_else = True
        elif stripped == "#endif":
            in_else = False

        if in_else:
            # Also handle single-line declarations
            if "partial " in line and ");" in line:
                for type_name, marshaller in sorted(TYPE_TO_MARSHALLER.items(), key=lambda x: -len(x[0])):
                    if type_name in line and f"MarshalUsing(typeof({marshaller}))" not in line:
                        attr = f"[MarshalUsing(typeof({marshaller}))] "
                        line = re.sub(
                            rf"\b(out|ref)\s+({re.escape(type_name)}\b)",
                            rf"\1 {attr}\2",
                            line,
                        )
                        line = re.sub(
                            rf",\s*({re.escape(type_name)}\s+\w+)",
                            rf", {attr}\1",
                            line,
                        )
                        line = re.sub(
                            rf"\(\s*({re.escape(type_name)}\s+\w+)",
                            rf"({attr}\1",
                            line,
                        )
            out.append(decorate_parameter_line(line))
        else:
            out.append(line)

    text = "".join(out)
    text = re.sub(
        r"\b(ref|out)\s+(\[MarshalUsing\(typeof\([^)]+\)\)\])\s+",
        r"\2 \1 ",
        text,
    )
    return text


def main() -> None:
    NATIVE_METHODS.write_text(process(NATIVE_METHODS.read_text()))
    print("Applied interop MarshalUsing attributes.")


if __name__ == "__main__":
    main()