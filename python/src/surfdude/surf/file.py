"""A file to send through a form field that takes one, such as a photo."""

from __future__ import annotations

import mimetypes
from dataclasses import dataclass
from pathlib import Path


@dataclass(frozen=True)
class File:
    """A value for a form field that takes a file.

    Put it in the values like any other value, and the control's own enctype decides how it is sent: a
    ``multipart/form-data`` control sends it as a file part.

        page.submit("add-photo", {"kind": "front", "file": photo})

    ``content_type`` is the media type sent with the part. Empty means it is worked out from the bytes.
    """

    name: str
    data: bytes
    content_type: str = ""

    def media_type(self) -> str:
        """The media type to send: the one given, or the one the bytes look like."""
        if self.content_type:
            return self.content_type
        return _sniff(self.data, self.name)


def file_bytes(name: str, data: bytes) -> File:
    """Make a File from bytes already in memory."""
    return File(name=name, data=data)


def file_from_path(path: str | Path) -> File:
    """Read a file from disk and name it after the last element of its path.

    A missing file raises FileNotFoundError, which names the path.
    """
    p = Path(path)
    return File(name=p.name, data=p.read_bytes())


_SIGNATURES = (
    (b"\xff\xd8\xff", "image/jpeg"),
    (b"\x89PNG\r\n\x1a\n", "image/png"),
    (b"GIF87a", "image/gif"),
    (b"GIF89a", "image/gif"),
    (b"%PDF-", "application/pdf"),
)


def _sniff(data: bytes, name: str) -> str:
    """The media type from the file's first bytes, then from its name, else generic binary."""
    for prefix, media_type in _SIGNATURES:
        if data.startswith(prefix):
            return media_type
    guessed, _ = mimetypes.guess_type(name)
    return guessed or "application/octet-stream"
