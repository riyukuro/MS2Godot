# parallel-lint

Lint for test fixtures that run side by side. The Ui and Formats test assemblies run their fixtures in parallel
(`[assembly: Parallelizable(ParallelScope.Fixtures)]`; `tests/Shared/ExclusiveFixtures.cs` makes `[NonParallelizable]` mean "runs
alone"). A fixture that assigns a process-wide static (a hook, a delegate, a clock or "override" field, an event handler, an
environment variable) changes it for every fixture running at that moment, and the failure shows up in another fixture, once in a
few runs. This lint finds the assignment in the fixture that does it. It reads whole files, not a diff, so the tree must stay clean.

    python3 -I tools/parallellint/parallel-lint.py             # from anywhere in the repo; --root DIR for another tree
    python3 -I tools/parallellint/parallel-lint.py --census    # every assignment found with its status (safe / racy / escaped), rc 0
    python3 -I tools/parallellint/selftest.py                  # the lint's own test, on a throwaway tree

Exit 0 clean, 1 on a hit, 2 on an internal error or a bad flag (a crash is never a finding and never clean). A hit prints
`file:line: <what> set in <fixture> ... -> fix`.

## What it flags
Only in a test project under `tests/` that declares a parallel assembly (`Parallelizable(ParallelScope.Fixtures|All|Children|Self)`),
in a type that is not non-parallel:
- an assignment (`=`, `+=`, `-=`, `??=`) to `Type.Member` where `Member` is a static, externally settable member of a type in `src/`,
  `game/` or the test project (`tests/Shared` included): a non-readonly field, a property with a public setter, an event, and
  a field with a private setter written by a static method of that type. A static member marked `[ThreadStatic]`, or a property
  that reads/writes an `AsyncLocal`/`ThreadLocal` field of its type, is per test and is not flagged (KeyInput.Shared).
- a call `Type.Method(` where the method is public/internal, named Set*/Use*/Install*/Override*/Restore*/Reset*/Enable*/Disable*/
  Configure*/Replace*/Swap*, and assigns a static of its own type in its body.
- `Environment.SetEnvironmentVariable`, `Directory.SetCurrentDirectory`, `Environment.CurrentDirectory =`, `Console.SetOut/SetError/SetIn`,
  `AppContext.SetSwitch`, `CultureInfo.DefaultThreadCurrent(UI)Culture =`.

A type is non-parallel when it, or a base class in the same test project, has `[NonParallelizable]` or `[Parallelizable(ParallelScope.None)]`,
or the enclosing test method has `[NonParallelizable]`. Such a type is safe in its tests and in [SetUp]/[TearDown], which run under the
exclusive lock, but not in `[OneTimeSetUp]`/`[OneTimeTearDown]` or a constructor, which run outside it
(see ExclusiveFixtures.cs): there, hold the lock with `ExclusiveFixturesAttribute.Hold()`/`Unhold()` or move the assignment into [SetUp].
A `[SetUpFixture]` is exempt: it runs before and after all the fixtures of its namespace, never beside them.

## Fixing a hit
1. Mark the fixture `[NonParallelizable]` (it runs alone; costs wall time in proportion to the fixture), or
2. make the hook per-instance (a field of the object under test instead of a static), or
3. back the product static with an `AsyncLocal` the way KeyInput.Shared is (a scope per test), or
4. add a same-line or comment-line-above `// parallel-ok: <reason>` when the static is safe by design. Qualifies: a value that is
   only read by the assigning fixture (a movie loaded by that fixture alone), a static under a lock the product also takes, an
   idempotent write of the same value from every fixture. Does not qualify: "restored in a finally" (another fixture sees it in between).

## Blind spots (it reads text, not types)
- Types are found by simple name (`Type.Member`, the last two names of a qualified path): a local variable or property named like a
  product type, with a settable member of the same name as a static of that type, is a false hit (silence with parallel-ok).
  A type declared in the same top-level fixture is never taken for the product's.
- Not seen: an assignment through a static import or an alias, `Type.Member.Inner = v` (the static's object mutated), a static set
  by reflection, a static written by a helper in tests/ that a fixture calls (the helper's own assignment is flagged only when its
  type is not non-parallel), a static method that sets a static through another call, an `init`-only or `ref` write, `Interlocked`.
- A static method counts as a setter by its name and by assigning a static of its own type, so `SkillTable.SetSource` (a dictionary
  add) is not seen. Assignments in comments and strings are ignored; strings with nested quotes inside `$"{..}"` holes can confuse the scan.
- Scopes are found by braces and statement text; a construct it cannot classify counts as a plain block, so the method-level
  `[NonParallelizable]` check and the one-time set-up check apply only to ordinary method declarations.
