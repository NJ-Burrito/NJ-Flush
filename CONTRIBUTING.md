# Contributing to NJ-Flush

Thanks for helping. Small pull requests with one topic each are easiest to review.

## Start here

- New? Look for issues labelled [good first issue](https://github.com/NJ-Burrito/NJ-Flush/labels/good%20first%20issue).
- Bug or idea: open an issue from the templates first, so we agree on the change before you write it.

## Run the checks

```bash
dotnet test tests/NJFlush.Tests --nologo
```

The same unit tests CI runs. `build.cmd` builds the exe.

## Rules

- Windows only. Keep the single-exe, no-installer promise.
- A change to what gets flushed needs a test in `tests/NJFlush.Tests`.
- One topic per branch, pull request into `main`.
- Deletions go to the recycle bin, never `rm -rf`.

## Commit messages

Imperative and scoped, for example `site: fix the Arabic footer link`.
