#!/usr/bin/env python3
"""Revert erroneous ref GitBuf parameters introduced by apply_interop_marshalers.py."""

import re
from pathlib import Path

NATIVE_METHODS = Path(__file__).resolve().parents[1] / "LibGit2Sharp" / "Core" / "NativeMethods.cs"


def process(content: str) -> str:
    content = content.replace("ref ref GitBuf", "GitBuf")
    content = re.sub(
        r"\[MarshalUsing\(typeof\(GitBufMarshaller\)\)\]\s+ref\s+GitBuf\b",
        "[MarshalUsing(typeof(GitBufMarshaller))] GitBuf",
        content,
    )
    content = re.sub(r"(?<!MarshalUsing\(typeof\(GitBufMarshaller\)\)\] )\bref\s+GitBuf\b", "GitBuf", content)
    return content


def main() -> None:
    text = NATIVE_METHODS.read_text()
    NATIVE_METHODS.write_text(process(text))
    print("Reverted ref GitBuf parameters in NativeMethods.cs")


if __name__ == "__main__":
    main()