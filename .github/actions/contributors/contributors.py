#!/usr/bin/env python3
"""Writes the pictures of everyone who helped WakeDog into a README. Standard library only.

Usage: contributors.py README.md

The list has the people who

- wrote a commit in either repository,
- shared a model and put their GitHub name in its manifest, or
- wrote an issue or pull request that a maintainer gave the label "thanks", unless they left the
  "Show my GitHub picture" box of the form empty.
"""
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

REPOSITORIES = ("iCodePoet/wakedog", "iCodePoet/wakedog-models")
MODELS = "https://raw.githubusercontent.com/iCodePoet/wakedog-models/main/index.json"
# Not people, or people who asked not to be shown. Lowercase.
HIDDEN = {"claude"}
START, END = "<!-- contributors:start -->", "<!-- contributors:end -->"
NAME = re.compile(r"[A-Za-z0-9](?:-?[A-Za-z0-9]){0,38}")
DECLINED = re.compile(r"^- \[ \] Show my GitHub picture", re.M)


def get(url):
    request = urllib.request.Request(url, headers={"User-Agent": "wakedog-contributors"})
    if url.startswith("https://api.github.com/") and os.environ.get("GH_TOKEN"):
        request.add_header("Authorization", "Bearer " + os.environ["GH_TOKEN"])
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def pages(path):
    page = 1
    while items := get(f"https://api.github.com/{path}{'&' if '?' in path else '?'}per_page=100&page={page}"):
        yield from items
        page += 1


def user(name):
    try:
        return get(f"https://api.github.com/users/{name}")
    except urllib.error.HTTPError as error:
        if error.code != 404:
            raise
        print(f"there is no GitHub user {name}")


def find():
    found = []
    for repository in REPOSITORIES:
        found += pages(f"repos/{repository}/contributors")
        for issue in pages(f"repos/{repository}/issues?labels=thanks&state=all"):
            if not DECLINED.search(issue["body"] or ""):
                found.append(issue["user"])
    known = {person["login"].lower() for person in found if person}
    makers = {word.get("contributor") for word in get(MODELS)["words"]}
    found += [user(name) for name in makers if name and NAME.fullmatch(name) and name.lower() not in known]
    return found


def pictures(found):
    people = {person["id"]: person["login"] for person in found
              if person and person["type"] == "User" and person["login"].lower() not in HIDDEN}
    lines = [
        f'<a href="https://github.com/{name}"><img src="https://avatars.githubusercontent.com/u/{number}?s=128&amp;v=4" '
        f'width="64" height="64" alt="{name}" title="{name}"></a>'
        for number, name in sorted(people.items(), key=lambda item: item[1].lower())
    ]
    you = "https://raw.githubusercontent.com/iCodePoet/wakedog/main/assets/contributors/you.svg"
    lines.append(f'<a href="https://github.com/iCodePoet/wakedog/blob/main/CONTRIBUTING.md"><img src="{you}" '
                 'width="64" height="64" alt="You?" title="You?"></a>')
    return "\n".join(lines)


def put(page, content):
    before, rest = page.split(START)
    return f"{before}{START}\n{content}\n{END}{rest.split(END)[1]}"


if __name__ == "__main__":
    readme = Path(sys.argv[1])
    content = pictures(find())
    readme.write_text(put(readme.read_text("utf-8"), content), "utf-8", newline="\n")
    print(content)
