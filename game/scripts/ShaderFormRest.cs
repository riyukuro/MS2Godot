using Godot;
using FileAccess = Godot.FileAccess;

namespace Ms2Godot;

/// <summary>
/// The part of the shader list setup had no time for (<see cref="PipelineWarmup"/> ends after <see cref="ShaderFormWarm.SetupMs"/>
/// on a slow machine): it goes on with <see cref="Workers"/> threads while the login and the character list stand, and stands still
/// from the moment a field loads (<see cref="Field.Underway"/>), so nothing of it runs beside a load or in play. The list's forms are in the order of their use, so what is
/// left are the rare ones. Setup counts as done, its stamp written, when the last form is: a game that is quit before
/// that runs setup again at its next start, which finds everything made so far in the caches and goes on from there.
/// </summary>
sealed partial class ShaderFormRest : Node
{
    const int Workers = 2;
    readonly ShaderFormWarm forms;
    readonly System.Action finished;

    ShaderFormRest(ShaderFormWarm forms, System.Action finished)
    {
        this.forms = forms;
        this.finished = finished;
        Name = nameof(ShaderFormRest);
        ProcessMode = ProcessModeEnum.Always;
    }

    internal static void Start(Node root, ShaderFormWarm forms, System.Action finished)
    {
        forms.Keep(Workers);
        root.AddChild(new ShaderFormRest(forms, finished));
    }

    public override void _Process(double delta)
    {
        forms.Go(!Field.Underway);
        if (!forms.Finished) return;
        GD.Print($"shader forms: the rest of the list is made, {forms.Done} of {forms.Total}");
        if (forms.Complete) finished();
        NativeHeap.TrimLater();
        SetProcess(false);
        QueueFree();
    }

    public override void _ExitTree() => forms.Stop();
}
