"""Tests for uploading a file through a form (multipart/form-data).

These are the Python copies of go/surf/multipart_test.go. A control whose enctype is multipart/form-data
takes files: a journey passes a File for the field, and the library sends a file part with the other
fields as ordinary form fields. Nothing in the journey names a path, a method or an encoding.
"""

from __future__ import annotations

import email
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import httpx
import pytest

from surfdude import AgentTraderDialect, File, Surfer, file_bytes, file_from_path
from surfdude.hypertext import InvalidInputError

PROFILE = '<https://agenttrader.net/profiles/envelope/v1>; rel="profile"'

UPLOAD_ACTION = {
    "rel": "add-photo",
    "action": "/photos",
    "method": "POST",
    "enctype": "multipart/form-data",
    "fields": [
        {
            "name": "kind",
            "required": True,
            "schema": {"type": "string", "enum": ["front", "rear", "odometer"]},
        },
        {"name": "caption", "required": False, "schema": {"type": "string"}},
        {"name": "file", "required": True, "schema": {"type": "string", "format": "binary"}},
    ],
}
JSON_ACTION = {
    "rel": "make-offer",
    "action": "/offers",
    "method": "POST",
    "enctype": "application/json",
    "fields": [{"name": "amount", "required": True}],
}


@dataclass
class Received:
    """What the upload route saw."""

    content_type: str = ""
    fields: dict[str, str] = field(default_factory=dict)
    filename: str = ""
    part_type: str = ""
    data: bytes = b""
    calls: int = 0


def _json(status: int, body: dict[str, Any]) -> httpx.Response:
    return httpx.Response(status, json=body, headers={"Content-Type": "application/json", "Link": PROFILE})


def make_surfer() -> tuple[Surfer, Received]:
    got = Received()

    def handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/":
            return _json(
                200,
                {"status": 200, "message": "OK", "data": [{"name": "Fake"}], "_actions": [UPLOAD_ACTION, JSON_ACTION]},
            )
        if request.url.path == "/photos":
            got.calls += 1
            got.content_type = request.headers.get("Content-Type", "")
            if not got.content_type.startswith("multipart/form-data"):
                return _json(415, {"status": 415, "message": "Not multipart", "data": []})
            raw = b"Content-Type: " + got.content_type.encode() + b"\r\n\r\n" + request.content
            for part in email.message_from_bytes(raw).get_payload():  # type: ignore[union-attr]
                payload = part.get_payload(decode=True) or b""
                if part.get_filename():
                    got.filename, got.part_type, got.data = part.get_filename(), part.get_content_type(), payload
                else:
                    got.fields[part.get_param("name", header="content-disposition")] = payload.decode()
            return _json(201, {"status": 201, "message": "Created", "data": [{"id": "pho_1"}]})
        return _json(404, {"status": 404, "message": "no", "data": []})

    client = httpx.Client(transport=httpx.MockTransport(handler), base_url="http://test")
    return Surfer.new("http://test/", AgentTraderDialect(), client=client), got


def test_sends_a_file_as_a_multipart_part_and_other_values_as_form_fields() -> None:
    surfer, got = make_surfer()
    photo = bytes([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]) * 100

    surfer.root().submit(
        "add-photo",
        {"kind": "front", "caption": "Front, near side", "file": File("front.jpg", photo, "image/jpeg")},
    )

    assert got.content_type.startswith("multipart/form-data; boundary=")
    assert (got.filename, got.part_type, got.data) == ("front.jpg", "image/jpeg", photo)
    assert got.fields == {"kind": "front", "caption": "Front, near side"}, "the file must not be a text field"


def test_the_type_is_worked_out_from_the_bytes_when_none_is_given() -> None:
    surfer, got = make_surfer()
    png = b"\x89PNG\r\n\x1a\n" + b"x" * 40

    surfer.root().submit("add-photo", {"kind": "rear", "file": file_bytes("rear.png", png)})

    assert got.part_type == "image/png"


def test_a_file_read_from_disk_takes_the_files_name(tmp_path: Path) -> None:
    path = tmp_path / "odometer.jpg"
    path.write_bytes(b"\xff\xd8\xff\xe0 odometer")
    surfer, got = make_surfer()

    surfer.root().submit("add-photo", {"kind": "odometer", "file": file_from_path(path)})

    assert (got.filename, got.data) == ("odometer.jpg", b"\xff\xd8\xff\xe0 odometer")
    with pytest.raises(FileNotFoundError, match="missing.jpg"):
        file_from_path(tmp_path / "missing.jpg")


def test_a_file_field_is_checked_against_its_schema_before_anything_is_sent() -> None:
    surfer, got = make_surfer()
    home = surfer.root()

    with pytest.raises(InvalidInputError, match="file"):
        home.submit("add-photo", {"kind": "front", "file": "front.jpg"})
    with pytest.raises(InvalidInputError, match="text"):
        home.submit(
            "add-photo",
            {"kind": "front", "caption": file_bytes("a.jpg", b"\x01"), "file": file_bytes("front.jpg", b"\x01")},
        )

    assert got.calls == 0, "nothing should have been sent"


def test_a_file_given_to_a_control_that_is_not_multipart_is_refused() -> None:
    surfer, _ = make_surfer()

    with pytest.raises(InvalidInputError, match="cannot take a file"):
        surfer.root().submit("make-offer", {"amount": file_bytes("a.jpg", b"\x01")})
