# Security policy / নিরাপত্তা নীতি

Nirapotta is a security app, so a weakness in it can hurt the people it is meant to protect. Please report vulnerabilities **privately**.

## How to report

Use GitHub's private reporting: **Security → Report a vulnerability** on https://github.com/dipro20debnath/Nirapotta/security. Only the maintainer sees the report. Please do not open a public issue for a vulnerability.

Useful to include: affected platform and version (Android: "Copy details for a bug report" on the home screen; Windows: the output of `Test-Nirapotta.ps1`), steps to reproduce, and what an attacker gains.

## What we care about most

- A way to make a fake bKash/Nagad/bank app look safe, or a genuine one look fake.
- Anything that lets another app or user on the device read Nirapotta's data, or talk to the Windows service in a way it should not allow (the named pipe accepts a fixed list of read-only commands).
- Accepting a threat feed that was not signed with the pinned key, or an older one (rollback).
- Editing or deleting the event log without the chain check noticing (see docs/EVENT_LOG.md for the limits we already know).
- A notification or screen that reveals a stalkerware finding to whoever installed the stalkerware.

Known limits are written down in docs/THREAT_MODEL.md and docs/DECISIONS.md; reports that go beyond them are very welcome.

## Supported versions

Only the latest release on Google Play and GitHub Releases gets fixes during the beta.

---

নিরাপত্তার কোনো দুর্বলতা পেলে প্রকাশ্য Issue-তে নয়, GitHub-এর **Security → Report a vulnerability** দিয়ে গোপনে জানান।
