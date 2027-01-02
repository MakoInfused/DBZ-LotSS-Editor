# Projects

A project keeps the original ROM as it is. Your changes are in a patch, which you can share, and the project file (`.lotss`) says where everything is.

| Part | What it is |
| --- | --- |
| Base ROM | The ROM without your changes. The editor only reads it. |
| Patch | An `.ips` file with your changes. **Save** (Ctrl+S) writes it. |
| Emulator | The program for **Tools > Test** (F9), and what it gets when it starts |

## Create one

**File > New project…** (Ctrl+N) asks for the files. The patch can be a new one or one which you already have. You can also open an `.ips` file with **File > Open…**, or drop it onto the window.

If you already have a changed ROM, open it first. Then create the project, choose the original as the base ROM, and turn on “Start with the changes in …”. What is different becomes the patch. It does not matter when only one of the two has the 512 more bytes at the start.

## Paths

Files next to the project file or below are stored with a relative path, so the whole folder can be moved. For other files, the button next to the path switches between a relative and a full path.

## Test

**Tools > Test** (F9) puts the base ROM and the changes together and starts the result in the emulator, also with changes which are not saved yet. The ROM for the test is in `%LocalAppData%\DBZ LotSS Editor\Test` and always has the same name, so the emulator finds its saved games again.

Snes9x needs no more arguments than `"{rom}"`, which stands for the path of this ROM. `-fullscreen "{rom}"` starts it without a window.

The editor asks before it starts a program which was not chosen on this computer, because a project from somebody else could name any program.

## See the original values

**Show original** (F8, next to the title of a page or under **Tools**) shows the base ROM on all pages instead of your version. The page, the tab and the entry stay the same. F8 again, or **Back to my version**, goes back.

* The original can only be viewed. Your changes, also those which are not saved yet, and the history stay as they are.
* Entries which you have added are not in the original, so another entry is shown for them.
* **Save**, **Export ROM…** and **Test** always use your version, and go back to it.
* A ROM which is opened without a project has no original to show.

## Other files

* **Save as…** saves a copy of the project with its own patch.
* **Export ROM…** (Ctrl+E) writes the changed ROM to a file, but never over the base ROM.
* The format of the project file is described in the toolkit, in `HexTools.Core/README.md`.
