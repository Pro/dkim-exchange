# AI usage

AI tools may be used when contributing to this repository. A person remains responsible for every submitted change.

Using an AI assistant is allowed for code, tests, documentation, review notes, and similar work. The result still has to be understood, reviewed, and tested by a human contributor.

The move from Exchange DKIM Signer 3.4.0 (April 2022, last release of [Pro/dkim-exchange](https://github.com/Pro/dkim-exchange)) to the current 3.5+ line was done in that way. AI tools helped with the migration. A person directed the work, reviewed the result, and tested it before it became the maintained 3.5+ product.

## Human control

The contributor who submits the change owns it. That person must:

- Read the full diff and understand what it does
- Be able to explain why the change is correct for this Exchange transport agent
- Check that it follows the product rules in `AGENTS.md`, including DKIM signing, settings reload, key handling, and installer behavior
- Keep private keys, production `settings.xml`, credentials, and other secrets out of AI tools and prompts
- Discard output that is unclear, unfocused, or that the contributor cannot defend

A change that no person has reviewed and can explain is not ready to merge.

## Proof

A contribution that used AI must show two things: a human controlled the work, and the change was tested enough for its risk.

Put that evidence in the pull request:

- That AI was used, and for which parts of the work
- What the human reviewed, including any AI output that was rejected or rewritten
- Which tests were run, with the commands and the results

Reviewers may ask the contributor to walk through the change. If that walkthrough cannot be given, the change is incomplete.

## Testing

Testing has to match the change:

- Documentation-only changes: read the updated pages and check the commands and links
- Code, test, or project-file changes: build and test with `.\build\build.ps1 -Configuration Debug`, or the matching configuration
- Packaging, installer, or release-file changes: run the full `.\build\build.ps1`
- Signing, settings reload, keys, sender trust, or install behavior: add or update focused tests, and run the relevant Exchange scenario when the behavior can only be shown on a server

Passing CI helps. It does not replace a human review of the diff, and it does not replace tests for the behavior that changed.

## What is not enough

These do not show human control or sufficient testing:

- Submitting AI output without reading it
- Relying on the tool's own claim that the work is correct or tested
- Tests that only show the generated code compiles
- A large mixed change that the contributor cannot walk through
