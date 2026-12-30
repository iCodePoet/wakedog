# Mascot

WakeDog is a puppy that dozes with its ears down and lifts one ear when it hears its word.

| File | Use |
| --- | --- |
| `wakedog.svg` | The main picture: a word was heard |
| `wakedog-listening.svg` | Listening, no word heard yet |
| `wakedog-word.svg` | Awake, being given a word |
| `banner.svg` | The top of the main README. The lettering is made of outlines from the [Fredoka](https://fonts.google.com/specimen/Fredoka) font (SIL Open Font License) |
| `icon.svg` | App icon. Square, so round the corners where the platform doesn't |
| `glyph.svg`, `glyph-ears-down.svg` | One color, for menu bars and other small sizes |

The Android icons in `android/app/src/main/res/drawable/` are the same shapes as vector drawables. The Windows icons in `windows/src/WakeDog/Assets/` are pictures of `icon.svg` and of the head in `wakedog-listening.svg` on gray, and the Linux icons in `linux/src/WakeDog/Assets/` are the same pictures. When you change the mascot, update them too.

These drawings were made for this project and are under the same [Apache License 2.0](../../LICENSE) as the code.
