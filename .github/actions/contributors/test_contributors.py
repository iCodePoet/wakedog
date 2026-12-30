"""python3 -m unittest discover .github/actions/contributors"""
import unittest
from unittest import mock

import contributors


def person(number, name, kind="User"):
    return {"id": number, "login": name, "type": kind}


ANSWERS = {
    "repos/iCodePoet/wakedog/contributors": [person(2, "Zoe"), person(9, "claude"), person(8, "github-actions[bot]", "Bot")],
    "repos/iCodePoet/wakedog-models/contributors": [person(2, "Zoe")],
    "repos/iCodePoet/wakedog/issues?labels=thanks&state=all": [
        {"user": person(3, "adam"), "body": "### Credit\n\n- [X] Show my GitHub picture with the contributors"},
        {"user": person(4, "shy"), "body": "### Credit\n\n- [ ] Show my GitHub picture with the contributors"},
        {"user": person(5, "coder"), "body": None},
        {"user": None, "body": "a deleted account"},
    ],
    "repos/iCodePoet/wakedog-models/issues?labels=thanks&state=all": [],
}
WORDS = {"words": [{"contributor": "maker"}, {"contributor": "zoe"}, {"contributor": "../x"}, {}]}


class Contributors(unittest.TestCase):
    def test_who_is_shown(self):
        with mock.patch.object(contributors, "pages", lambda path: ANSWERS[path]), \
             mock.patch.object(contributors, "get", lambda url: WORDS), \
             mock.patch.object(contributors, "user", lambda name: person(6, name)):
            shown = contributors.pictures(contributors.find())
        names = [line.split('alt="')[1].split('"')[0] for line in shown.splitlines()]
        self.assertEqual(names, ["adam", "coder", "maker", "Zoe", "You?"])

    def test_only_the_marked_part_changes(self):
        page = f"above\n{contributors.START}\nold\n{contributors.END}\nbelow\n"
        self.assertEqual(contributors.put(page, "new"), page.replace("old", "new"))


if __name__ == "__main__":
    unittest.main()
