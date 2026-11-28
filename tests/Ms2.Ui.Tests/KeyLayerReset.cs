using System;
using Ms2.Ui;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

// KeyInput.Shared is the client's one s_keyInput, a process-wide static the game reads and writes on its main thread only.
// Tests run side by side (fixtures in parallel) and many show a modal dialog, which takes a key layer: on the one shared
// instance, two workers mutated its plain sets and counts at once (a torn update left a count above 0 with an empty set,
// which no release could clear) and saw each other's layers (MoveHeld true in a test that showed nothing). So every test
// gets its own fresh layers (KeyInput.BeginScope, an execution-flow local the game never opens) from before its SetUp to
// after its TearDown. What a test leaves held is dropped with its scope. A fixture's OneTimeSetUp runs outside any test (NUnit
// starts a suite's actions after it), on the process-wide layers, which a lock keeps whole when two setups show dialogs at once.
[assembly: Ms2.Ui.Tests.KeyLayerReset]

namespace Ms2.Ui.Tests;

[AttributeUsage(AttributeTargets.Assembly)]
public sealed class KeyLayerResetAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test) => KeyInput.BeginScope();

    public void AfterTest(ITest test) => KeyInput.EndScope();
}
