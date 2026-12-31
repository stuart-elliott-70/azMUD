# azMUD User Guide

This guide is built into azMUD's help window (Help › Contents) next to the zScript reference. Each `##` heading is a
topic. Links to other topics are written `[text](topic title)`; a `#command` or `%function` in backticks links to its
reference entry.

## Welcome to azMUD

azMUD is a MUD client for macOS (and Windows and Linux) that carries on from zMUD and cMUD. It runs cMUD's scripts,
packages and maps: zScript and Lua, triggers, aliases, variables, buttons, the status bar and the automapper.

Where to start:

- [Getting started](Getting started): connect to your first MUD.
- [Importing from cMUD and zMUD](Importing from cMUD and zMUD): bring your sessions, packages and maps over.
- [The command line](The command line): what you can type, and the keys it understands.
- [The mapper](The mapper): the automapper and speedwalking.
- [Timers](Timers): countdowns on the screen, for spells, cooldowns and anything else that takes time.
- [Differences from cMUD](Differences from cMUD): what works differently, and what azMUD does not have.

The zScript reference is in the same window: search for a command (`#ALIAS`), a function (`%len`) or a word. The help
window's Back and Forward buttons (Alt+Left and Alt+Right; ⌘[ and ⌘] on a Mac) go through the topics you have
read.

## Getting started

1. azMUD opens the sessions list when it starts. Click **New**, type the session's name, the MUD's host and its port,
   and click **Save**.
2. If you want azMUD to log you in, type your character's name and password. "Save the password" keeps it in the
   macOS Keychain (or Windows' or Linux's password store), never in azMUD's files. Leave both blank and azMUD watches your
   next login and offers to make the login triggers (cMUD's AutoLog).
3. Click **Connect** (or double-click the session). The session opens in a tab: the MUD's output, the command line
   under it, and the status bar.
4. Type commands and press Enter. After Enter the command stays on the line, selected, so Enter sends it again and
   typing replaces it, as in cMUD.

Next: [Connecting and the sessions list](Connecting and the sessions list), [The command line](The command line).

There is also a built-in practice world: run azMUD with `--demo` to connect to it without a network.

## Connecting and the sessions list

The sessions list (File › Open Session…) holds your sessions. Changes you make to a session are a draft until you click
**Save**; **Revert** throws them away, and azMUD asks before it loses unsaved changes.

- **Connect** opens the session and connects. **Open Offline** opens it without connecting, to edit its scripts or look
  at its map.
- **Folders**: click New Folder, then drag sessions onto the folder. Double-click a folder to open it; ".." goes back
  up. **Show All** lists every session wherever it is.
- **Notes** are shown under the list when a session is selected; double-click them to edit them.
- **Icon**: an image file shown beside the session's name.
- **Prompt for password**: with a password set, azMUD asks before the session is opened or its details are shown. On a
  Mac this is Touch ID or your Mac's password; elsewhere, the session's password.
- **Lookup** and **Ping** check the host before you connect.

File › Open Recent and, on a Mac, the Dock icon's menu list the sessions you connected to last, so you can open one
without the list. File › Save Session As… saves the open tabs as one session that opens them all together.

See also: [Importing from cMUD and zMUD](Importing from cMUD and zMUD), [Where azMUD keeps your data](Where azMUD keeps your data).

## Importing from cMUD and zMUD

azMUD reads cMUD's and zMUD's files directly; it never changes the originals.

- **Your session list**: in the sessions list, click **Import cMUD Sessions…** and choose cMUD's `sessions.db` (in
  cMUD's data folder, often `Documents\My Games\CMUD`). Hosts, ports, characters, saved passwords, Last Connected and
  Total Time, and "Prompt for password" come over.
- **Settings**: File › Import from zMUD or cMUD… reads a cMUD package (`.pkg`), an XML export, a zScript text export or a
  session folder into the open session (or a new one). For zMUD scripts azMUD offers to convert zMUD's syntax to cMUD's,
  and shows a Compatibility Report of what it changed. zMUD scripts that build settings with `%%1` need Preferences ›
  Scripting › "zMUD compatibility: %1 and %%1 in settings made by scripts", because cMUD reversed the meaning of `%1`
  and `%%1` there.
- **Maps**: Tools › Map › Import Map… opens a cMUD or zMUD map. "Copy into Session" (the default) copies it into the
  session's folder, so the original is never written.
- **Layouts**: File › Import cMUD Layout… reads a cMUD window layout (`.xly`).
- **PuTTY**: File › Import from PuTTY… brings PuTTY's saved sessions over as azMUD sessions.

Tools › Check Scripts… checks every script of a session for syntax errors and zMUD-only syntax, and File › Export
Settings… writes your settings back as a cMUD package or XML.

See also: [Differences from cMUD](Differences from cMUD), [Packages and the package editor](Packages and the package editor).

## The command line

What you type is sent to the MUD, unless it is a script: `#commands`, `@variables`, `%functions`, aliases,
speedwalks (`.3n2e`) and `;` between commands work as in cMUD. A line that starts with `` ` `` is sent exactly as typed.

Keys:

- **Enter** sends; **Shift+Enter** starts a new line; **Ctrl+Shift+Enter** (⌘⇧↩ on a Mac) opens the command editor.
- **Up** and **Down** go through the command history; **Ctrl+Up** and **Ctrl+Down** (⌘ on a Mac) find the commands that
  start with what you typed; **Alt+Down** keeps the line in the history without sending it.
- **Tab** completes a word from the tab-completion words and the MUD's output; **Shift+Tab** from the output only.
- **Esc** clears the line and stops running scripts.
- **F1** (⇧⌘? on a Mac) opens the help at the command under the caret.

Misspelled words are underlined; right-click one for suggestions. With Auto Correct on (Preferences › User Interface ›
Spelling) common typing slips are fixed as you type. Actions › Pick Colour… puts a colour's name or `$RRGGBB` code at the
caret, for `#COLOR` or `%ansi`.

The Actions menu makes settings from what you are doing: Make Alias…, Make Trigger…, Define Macro Key…, Record Path and
more. See `#ALIAS`, `#TRIGGER` and `#PATH` in the reference.

## The mapper

Tools › AutoMapper shows the map beside the output. When the MUD sends room data (GMCP or MXP), azMUD maps as you walk;
otherwise Map Preferences › Configuration sets up how rooms are recognised in the MUD's text, and the map's Config ›
New Configuration… walks you through it.

- In Map mode a double-click on a room walks there (speedwalking), as `#WALK` does.
- Edit mode lets you draw and move rooms and exits; Tools › Room Properties… edits the selected room.
- To lead an exit to a room anywhere on the map, also in another zone: open Room Properties, click Exits, select the exit
  and press **#** under the list. Type the number of the room. **The way back** is optional: a direction (`up`) or a
  command (`enter portal`) makes the exit back from there; left empty, the link is one-way, unless that room already has
  an exit leading here. Undo takes it all back in one step.
- A zone can have a picture behind it: Zone › Zone Properties… (Edit map must be on), **Picture**, **Browse…**. Choose a
  PNG, JPG, BMP, GIF or WebP file, then **Repeated as tiles** (for textures such as parchment or stone) or **One picture
  behind the whole zone** (for a drawn map, which zooms with the rooms). Move the slider until the rooms stand out: the
  map shows it as you drag, and Cancel leaves the zone as it was. A picture kept in the same folder as the map file is
  stored by its name only, so the two can be moved together. If the file has gone, the background colour is shown.
  Ready-made tiles are in the source's `extras/zone-backgrounds` folder.
- Several sessions can share one map file; each keeps its own position on it.
- Tools › Map › Export Map Image… saves the map as a picture.

See `#WALK`, `#TELEPORT` and `%roomvnum` in the reference, and the Mapper Reference (Help › Mapper Reference) for the
mapper's commands and functions.

## Timers

A timer counts down in a window of its own and can run commands when it reaches zero: how long a spell still lasts, when
a skill is ready again, when a shop restocks. Make one with the toolbar's **Timers** button or with `#SETTIMER`, by hand
or from a trigger.

**Make a timer by hand**

1. Click **Timers** on the toolbar (or Tools › Timers…).
2. Type a **Name** and a **Duration**. All of these are two minutes: `120`, `2:00`, `00:02:00`, `2m`. A variable such as `@ShieldTime` works too; it is read each time the timer starts. To count down to a time on the clock, type it with am or pm (`5:30pm`, `5pm`) or with `at` (`at 17:30`): the timer works out how long that is, and takes tomorrow's if today's has passed. `17:30` on its own is 17 minutes 30 seconds.
3. In **When done**, type the commands to run at zero, for example `#ECHO Shield is down.` Leave it empty for a timer that only shows.
4. **Window** is where the timer is shown: `Timers`, or the name of any other window.
5. Click **Save**, or **Save and Start**.

**The buttons under a timer**

- **Start** starts it, or goes on with a paused one.
- **Pause** holds it where it is.
- **Stop** goes back to the full time and waits. The commands do not run.
- **Reset** goes back to the full time. A running timer keeps running.
- **Edit** (the pencil) opens it in the timers editor.
- **Delete** (the bin) removes it.

**The Timers window**

The window opens at the top right of the output and stays in front. Move it, resize it, or dock it like any other panel;
it opens again where you left it. Layout › Panels and Layout › Float Panel list it, also while it is closed. The timers
fill the window: one has all of it, two have half each, and so on. To choose the font or a fixed size yourself, use the
timers editor, or right-click the window and choose **Window Options…**. Clear the size to have them fill the window again.

**Commands**

Every button has a command, so triggers, aliases, macros and buttons can do the same:

- `#SETTIMER` makes a timer, or changes the one of that name, and starts it.
- `#STARTTIMER` starts it, or goes on with a paused one.
- `#PAUSETIMER` holds it.
- `#STOPTIMER` goes back to the full time and waits.
- `#RESETTIMER` goes back to the full time and keeps running if it was.
- `#DELETETIMER` removes it.
- `#COUNTDOWN` does all of these in one command, and alone it lists the timers.
- `%countdown` gives the seconds left, and can set them.

**Examples**

A two minute timer that says when it is over:

```
#SETTIMER Shield 120 {#ECHO Shield is down.}
```

Start it when the spell is cast, and remove it if the shield breaks early:

```
#TRIGGER {^A shimmering shield surrounds you} {#SETTIMER {Shield} {00:02:00} {#ECHO Shield is down.}}
#TRIGGER {^Your shield shatters} {#DELETETIMER Shield}
```

Cast again by itself when the time is up:

```
#SETTIMER {Shield} {2m} {cast shield}
```

Do something only while a timer runs, or say how long is left:

```
#ALIAS bash {#IF (%countdown(Bash) > 0) {#ECHO Bash is ready in %countdown(Bash) seconds.} {~bash;#SETTIMER Bash 30}}
```

Keep the length in a variable, to change it in one place:

```
#VAR ShieldTime 2:30
#SETTIMER Shield @ShieldTime
```

Give a running timer another 30 seconds:

```
#CALL %countdown(Shield, %eval(%countdown(Shield) + 30))
```

Show a timer at the top of your chat window instead:

```
#SETTIMER {Food} {30m} {eat bread} {Chat}
```

**Good to know**

- Put a name with spaces in braces: `#PAUSETIMER {Ice Shield}`.
- Each session keeps its own timers. A running one goes on while azMUD is closed. If it ends meanwhile it shows Done, and its commands do not run.
- `#TIMER` is something else: the tick timer, which counts down to the MUD's tick. For a repeating job, or one at a fixed time of day, use `#ALARM`.

## Packages and the package editor

View › All Settings (Ctrl+Shift+E; ⇧⌘E on a Mac) opens the package editor: every alias, trigger, variable, macro, button and the rest, in their
class folders. As in cMUD, a setting's changes are a draft until you click **Save**; Undo and Redo go through your edits.

- The Pattern Wizard builds a trigger from a line of the MUD's output; the Trigger Tester tries a pattern on text.
- Ctrl+click (⌘-click on a Mac) a name in a script to go to its setting; Back and Forward return.
- Packages (`.pkg` files) are settings shared between sessions: load, create and unload them in the editor. azMUD keeps
  its own package library in `~/.azMUD/packages`.

See also: [Importing from cMUD and zMUD](Importing from cMUD and zMUD).

## The Claude assistant

If Claude Code (Anthropic's `claude` command-line tool) is installed and you are logged in, azMUD can write settings for
you. Without it you see none of this.

- In the package editor, click **✦ Ask Claude…** (or Edit › Ask Claude…, or right-click the tree). The Claude pane opens
  docked in the editor, about the class and setting you selected. `#CLAUDE` and Tools › Claude Assistant open it in the
  session window; `#CLAUDE make an alias that eats bread` also sends the message.
- Say what you want, for example "when I'm hungry, eat bread from my bag", or what to fix ("my heal alias casts the
  wrong spell"), and press Enter (⇧Enter for a new line). Claude reads azMUD's command reference, your settings, your
  variables and the recent output, checks what it writes with azMUD's own compilers, and tests it.
- Its answer is a card: each setting is **New**, a **Change** to one of yours (shown as before and after) or a
  **Delete**, with an explanation. Claude picks the class of a new setting (you can change it on the card). **Apply
  changes** (or **Add to package**) puts the ticked ones in the package editor as unsaved changes: Save keeps them, Undo or
  Revert takes them back. **Discard** drops them.
- Keep the conversation going ("make it eat two"). The title at the top lists your conversations with this session: go
  back to one, or start a new one with the bubble button; the old ones stay. **⋯** picks the model and effort for this
  chat; **Cancel** stops Claude.

What Claude may do:

- **Read** your session: the reference, your settings, your variables and the recent output (lines shown while the MUD
  asked for a password are hidden, and your saved password is masked).
- **Test in a sandbox** whenever it likes: a throwaway copy of your settings runs against lines it pretends came from the
  MUD. The pane shows what the sandbox displayed and what it *would* have sent. Nothing reaches your session or the MUD.
- **Act in your real session only with your permission**, every time: sending a command to the MUD, or running an alias,
  macro, button, event, function or script. The pane shows exactly what would run and why, with **Allow** and **Deny**,
  and Claude waits for you. There is no "always allow", and scripts (including `#CLAUDE`) cannot answer for you.

Your messages, the session's recent output, its variables and its settings are sent to Anthropic through Claude Code.
Preferences › Agents (shown only when Claude Code is installed) can keep the output to yourself ("Let Claude see the
scrollback"), and sets the model, the effort, the language of new settings (zScript, or Lua: Claude is expected to write
Lua more reliably than zScript, while zScript keeps new settings consistent with cMUD and your existing packages), and
how long a silent Claude is given before it is stopped.

## Preferences

azMUD's Preferences (Options › General…; ⌘, on a Mac) follow cMUD's: the same categories and pages, the same
names, and cMUD's `%pref` IDs for scripts. Each preference has an "All sessions" value, and a session can have its own
(Options › Session Properties…). A search box finds a preference by name. Nothing changes until you click OK or Apply;
Cancel throws the changes away.

## Differences from cMUD

azMUD follows cMUD 3.34 closely, but some things are different:

- **Menus and keys**: the menus are cMUD's session window menus. On a Mac the shortcuts use ⌘, and the plain Ctrl
  letters belong to your macros, so cMUD's Ctrl-letter quick keys are menu commands (Actions › Make Alias…, Define
  Macro Key…).
- **Passwords** are kept in the system's password store (the Keychain on a Mac) instead of cMUD's master password.
  "Prompt for password" uses Touch ID or your Mac's password.
- **Desktop icons**: in their place, File › Open Recent and the Dock icon's menu open your recent sessions.
- **Saving**: the sessions list and the package editor have explicit Save and Revert, and Preferences OK, Apply and
  Cancel; nothing changes until you save.
- **Look**: azMUD has its own dark (or light) theme rather than cMUD's Windows themes (Options › Theme).
- **#READ** runs a script file one line at a time. cMUD joins a `{...}` block that spans lines into one statement and
  skips lines starting with `;`; turn on Preferences › Scripting › cMUD Compatibility › "#READ works statement by
  statement" for that.
- **Scripting languages**: zScript and Lua. VBScript, JScript, COM objects and DDE are Windows-only and not available.
- **Not there yet**: cMUD's database window and its community package library. Database commands (`#DB…`) work on
  azMUD's own files.
- **Your data** is in one folder; see [Where azMUD keeps your data](Where azMUD keeps your data).

## Where azMUD keeps your data

Everything is in `~/.azMUD` (`%USERPROFILE%\.azMUD` on Windows):

- `azMUD.json`: the preferences.
- `sessions/<session>/`: one folder per session, with its settings (`session.azmud.json`), its map, logs, sounds,
  scripts and window layout. A session folder can be copied or moved as it is.
- `packages/<package>/`: the shared package library.

Passwords are not in these files: they are in the system's password store. Files imported from cMUD are copied in;
the originals are not changed.
