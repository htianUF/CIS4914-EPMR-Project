# Project instructions

This project is an adapted Guitar Hero clone.

## User Story

Our user, Jeff, recently suffered a stroke, resulting in reduced mobility and dexterity in his right arm, especially in fine motor function in his fingers. Shortly after his stroke, his physical therapy specialist guiding his recovery recommends our platform, which Jeff uses to supplement his recovery plan. After setting up the platform and following the guided tutorial, he begins using it regularly. The gamification elements keep him engaged and consistently using the platform throughout his recovery. Every week, he checks his progress dashboard online and notices his pinching strength is getting stronger, which further encourages him to stay consistent! Along his recovery, Jeff’s specialist is able to track his progress and make corrections if needed.

## Unity validation

If a real Unity compilation cannot run within the sandbox, have the user run and validate it in their Unity Editor. State clearly which checks ran locally and which require their validation. This keeps the user in control of Unity compilation on their machine.

## Running unit tests

1. Open this project in the Unity Editor and let scripts finish compiling.
2. Open the Test Runner, select **Edit Mode**, and run the `<test_suite>.Tests` assembly (or **Run All**) for whichever test suite you are trying to run.

If Unity compilation or the Test Runner cannot run in the sandbox, ask the user to perform this validation in their Editor and report the result.

## Chart File Format

Our app reads from a notes.chart file under each song to populate a queue of Note objects that will be spawned during runtime. The chart file format specification is at docs/chart-file-format-spec.pdf

## Coding Style
Prefer readability over cleverness. Avoid excessive safety checks for early returns.