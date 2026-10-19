# Project instructions

This project is an adapted Guitar Hero clone.

## Unity validation

If a real Unity compilation cannot run within the sandbox, have the user run and validate it in their Unity Editor. State clearly which checks ran locally and which require their validation. This keeps the user in control of Unity compilation on their machine.

## Running unit tests

1. Open this project in the Unity Editor and let scripts finish compiling.
2. Open the Test Runner, select **Edit Mode**, and run the `<test_suite>.Tests` assembly (or **Run All**) for whichever test suite you are trying to run.

If Unity compilation or the Test Runner cannot run in the sandbox, ask the user to perform this validation in their Editor and report the result.

## Chart File Format

Our app reads from a notes.chart file under each song to populate a queue of Note objects that will be spawned during runtime. The chart file format specification is at docs/chart-file-format-spec.pdf

