using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>
/// The beauty shop sub scene's own movie (uiscenegamebeautyshop, AS class scaleform.ms2.scene.SceneGameBeautyShop): the exit
/// button over the shop. UISceneGameBeautyShop (0x620001f) is a UISceneEntity: entering the scene loads its swf on the scene
/// layer (vfunc_48 @0x1422e7b20, m_2c 0xc from the ctor, uisceneentity.cpp:27-33), the load runs ASScene::Enter ("enter",
/// OnLoadInit @0x1422e7d90 then vfunc_50 @0x1422e7cd0, asscene.cpp:25-28) and leaving runs ASScene::Leave ("leave", vfunc_49
/// @0x1422e7bd0 then vfunc_51) before the swf goes (FUN_1422dc080). The movie's only call, "OnExit" (the exit button), is
/// UISceneGameBeautyShop::vfunc_28 (@0x141ac8370, uiscenegame.cpp:497-513), which <see cref="BeautyShopScene.OnExit"/> holds.
/// UISceneGameBeautyShop::vfunc_50 (@0x141ac8290, :470-478) also invokes "setItemEditMode" on the movie for dialog 0x4e24;
/// the AS class has no such method, so the call does nothing in the client either and is not made.
/// </summary>
public sealed class SceneGameBeautyShopController : UiController
{
    public override string Movie => "uiscenegamebeautyshop";
    protected override string EntityMethod => "onExit";
    const string EntityClass = "scaleform.ms2.scene.SceneGameBeautyShop";
    /// <summary>The root is the scene class; found by it (its methods are not in the public namespace the method search uses).</summary>
    public override AsObject FindEntity() => Native != null ? Native.View.Open(Host) : FindByClass(EntityClass);
    /// <summary>The button drawn by the engine; null while the movie shows it.</summary>
    public SceneExitWindow Native;
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        var (x, y) = Native.On(stageW, stageH);
        Host.Set(Host.Entity, "x", x);
        Host.Set(Host.Entity, "y", y);
        return true;
    }
    /// <summary>A phone's button is laid out in the screen's own pixels.</summary>
    public override (float W, float H) MinStage => Native?.Room is { } r ? (r.Screen.Width, r.Screen.Height) : base.MinStage;
    public override bool FillsStage => Native is { Room: not null };
    public override bool FullViewportOverlay => Native is { Room: not null };
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.Scene;
    public override string TypeName => "SceneGameBeautyShop";

    /// <summary>The scene's state the exit answers from (the dialog it opened).</summary>
    public BeautyShopScene Scene;

    /// <summary>OnLoadInit's ASScene::Enter.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Native == null) Host.Invoke("enter");
    }

    /// <summary>vfunc_49's ASScene::Leave, before the host unloads the movie.</summary>
    public void Leave()
    {
        if (Native == null && Host?.Entity != null) Host.Invoke("leave");
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnExit", StringComparison.OrdinalIgnoreCase)) { Scene?.OnExit(); return true; }
        return false;
    }
}
