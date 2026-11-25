from __future__ import annotations

import json
from typing import Any
from urllib.parse import urlencode, urljoin

import httpx

from surfdude.dialect import HTTPResponse, Registry
from surfdude.hypertext import Control, InvalidInputError
from surfdude.surf.file import File
from surfdude.surf.values import expand, nest


def build_request(
    reg: Registry,
    base: str,
    control: Control,
    vals: dict[str, Any],
    token: str,
) -> httpx.Request:
    target, used = expand(control.href, vals)
    url = urljoin(base, target)
    rest = {k: v for k, v in vals.items() if k not in used}
    method = control.http_method()
    headers: dict[str, str] = {"User-Agent": "surfdude-python"}
    content: bytes | None = None

    if method in ("GET", "HEAD", "DELETE"):
        if rest:
            sep = "&" if "?" in url else "?"
            url = f"{url}{sep}{urlencode({k: str(v) for k, v in rest.items()})}"
    elif rest:
        enc = control.enctype
        if not enc:
            first = reg.first()
            enc = first.body_type() if first else ""
        files = {k: v for k, v in rest.items() if isinstance(v, File)}
        if enc.startswith("multipart/form-data"):
            # httpx writes the body and the Content-Type with its boundary. A text value goes as a part
            # with no file name, so a form with only text is still multipart. Keys are in order, so the
            # body is the same every time for the same values.
            parts = [
                (k, (v.name, v.data, v.media_type()) if isinstance(v, File) else (None, str(v)))
                for k, v in sorted(rest.items())
            ]
            return httpx.Request(method, url, headers=_with_accept(reg, control, token, headers), files=parts)
        if files:
            name = min(files)
            raise InvalidInputError(
                rel=control.rel,
                name=name,
                reason=f"this control sends {enc or 'application/json'}, not multipart/form-data, so it cannot take a file",
            )
        if enc.startswith("application/x-www-form-urlencoded"):
            content = urlencode({k: str(v) for k, v in rest.items()}).encode()
            headers["Content-Type"] = enc
        else:
            content = json.dumps(nest(rest)).encode()
            headers["Content-Type"] = enc or "application/json"

    return httpx.Request(method, url, headers=_with_accept(reg, control, token, headers), content=content)


def _with_accept(reg: Registry, control: Control, token: str, headers: dict[str, str]) -> dict[str, str]:
    """Add the headers every request carries: what we accept, a stale-write guard, and the bearer token."""
    accept = reg.accept()
    if accept:
        headers["Accept"] = accept
    if control.if_match:
        headers["If-Match"] = control.if_match
    if token:
        headers["Authorization"] = f"Bearer {token}"

    return headers


def response_from_httpx(resp: httpx.Response) -> HTTPResponse:
    headers: dict[str, list[str]] = {}
    for key, value in resp.headers.multi_items():
        headers.setdefault(key, []).append(value)
    return HTTPResponse(status_code=resp.status_code, headers=headers, body=resp.content)
