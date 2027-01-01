# claude-multilogin

Run two or more Claude Desktop accounts side by side on Windows. Each account gets its own profile, its own shortcut and its own labelled icon on the taskbar, so you can always see which one you are in.

> Unofficial community project. Not made, endorsed or supported by Anthropic. "Claude" is a trademark of Anthropic.

## Install

You need Windows 11 and [Claude Desktop](https://claude.com/download) (the current MSIX version). Nothing else: the small helper program is built on your own PC with the C# compiler that comes with Windows.

```powershell
git clone https://github.com/FischerMT/claude-multilogin
cd claude-multilogin
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Accounts "Work,Personal"
```

Use any names you like, and more than two if you need them. **The first name is the account you are signed in to now.** It keeps Claude's default profile, and nothing in it is changed.

Then:

1. Right-click each new desktop shortcut and choose **Show more options > Pin to taskbar**.
2. Unpin the normal Claude icon if you have it pinned.
3. Open the other shortcuts and sign in. Prefer the code sent by email: browser sign-in (such as Google) returns through a `claude://` link, which probably opens your default profile instead.

## How it works

- **Separate profiles.** Claude is started with `--user-data-dir`, which gives each extra account its own data folder in `%USERPROFILE%\ClaudeMultilogin\profiles`. The app itself is not copied or modified, so updates work as usual.
- **Separate taskbar icons.** All Claude windows normally share one app id, so Windows groups them together. `ClaudeMultilogin.exe` gives each account's windows their own id (AppUserModelID) and icon, matching the shortcut.
- **Small background process.** The helper runs while Claude is open, because new windows need the id too. It exits about 30 seconds after Claude closes. It makes no network connections.
- **Icons are drawn locally** from the logo in your installed Claude app.

## Good to know

- `~/.claude` (Claude Code settings, skills and global `CLAUDE.md`) is shared by all accounts, and so are your files and Git sign-in.
- Desktop MCP servers and scheduled tasks are separate for each profile. Scheduled tasks only run while that profile is open.
- If you open Claude from the Start menu, its window may sit under a plain Claude icon. Click the matching shortcut to fix it.
- The taskbar keeps its own copy of a pinned shortcut. If you see duplicate icons after reinstalling, unpin and pin again.
- Run `install.ps1` again to add accounts. Keep the existing names and their order, because the name decides the profile folder.
- `--user-data-dir` is not an officially documented option, so a Claude update may break this. Last tested with Claude 20.3155.2 on Windows 11, January 2027.

## Uninstall

Close the extra Claude windows. Delete the shortcuts and `%USERPROFILE%\ClaudeMultilogin`. That also deletes the local data of the extra profiles. Your default profile is not affected.

**Never share or commit the `profiles` folder.** It contains your sign-in.

## Credits

The separate-profile idea comes from [Chad Timblin's multi-account guide](https://chadtimbl.in/writings/claude-workflow-tips.html#multiple-accounts).

## License

[MIT](LICENSE)
