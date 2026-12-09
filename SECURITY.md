# Security

my-console changes Windows deeply (automatic sign-in, admin rights, startup tasks that run as SYSTEM), so a security
problem in it matters. Please don't report one in a public issue.

## Reporting

Use [Report a vulnerability](https://github.com/krishneel94/my-console/security/advisories/new) on the Security tab.
Only the maintainer sees it. Say what you found, how to reproduce it, and which version (`VERSION`, or
Playnite > Utilities > Update my-console) you ran.

You'll get a reply within a week. Fixes go out as a new release, and the advisory is published once people can update.

## Supported versions

Only the latest release gets fixes.

## What setup does on purpose

These are choices setup asks about, not bugs:

- The console account signs in with no password (asked; `"autologon": false` turns it off). Windows doesn't allow a
  blank password over the network, so it can't be used for SSH, Remote Desktop or file sharing.
- The console account is an administrator (asked), so admin prompts can be answered from the couch.
- Windows Update can be paused (asked; off by default).
- SSH is a separate key-only admin account, and only when you give a key.

## How releases are checked

- Every download setup makes is pinned to a version and its SHA-256 ([defaults.psd1](defaults.psd1)).
- Release zips are signed with an SSH key; Update my-console checks the signature before it installs anything.
- Release builds carry GitHub build provenance.
