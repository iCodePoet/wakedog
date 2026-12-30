#!/usr/bin/env python3
"""Checks a built copy of the website: links, headings, and what search engines read.

Usage: check-site.py <folder> <path the site is served at, such as /wakedog>
"""
import sys
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import urldefrag


class Page(HTMLParser):
    def __init__(self, html):
        super().__init__()
        self.links, self.ids, self.h1, self.description, self.no_alt = [], set(), 0, "", 0
        self.feed(html)

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        self.h1 += tag == "h1"
        self.ids.add(attrs.get("id"))
        self.links += [attrs[name] for name in ("href", "src") if attrs.get(name)]
        self.no_alt += tag == "img" and "alt" not in attrs
        if tag == "meta" and attrs.get("name") == "description":
            self.description = attrs.get("content", "")


root, base = Path(sys.argv[1]), sys.argv[2].rstrip("/")
pages = {path: Page(path.read_text("utf-8")) for path in sorted(root.rglob("*.html"))}
problems = [] if pages else ["there are no pages"]

for path, page in pages.items():
    name = path.relative_to(root)
    if page.h1 != 1:
        problems.append(f"{name}: has {page.h1} main headings instead of 1")
    if page.no_alt:
        problems.append(f"{name}: has a picture without alt text")
    if name.name != "404.html" and not 70 <= len(page.description) <= 170:
        problems.append(f"{name}: the description has {len(page.description)} characters, not 70 to 170")
    for link in page.links:
        if link.startswith(("https://", "http://", "mailto:")):
            continue
        url, anchor = urldefrag(link)
        target = path
        if url:
            if not url.startswith(base + "/"):
                problems.append(f"{name}: {link} does not start with {base}/")
                continue
            target = root / url[len(base) + 1:]
            if url.endswith("/"):
                target /= "index.html"
        if not target.is_file():
            problems.append(f"{name}: {link} does not exist")
        elif anchor and anchor not in pages[target].ids:
            problems.append(f"{name}: {link} has no such section")

print("\n".join(problems) or f"{len(pages)} pages are fine")
sys.exit(bool(problems))
