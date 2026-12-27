using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The token pocket drawn natively: the picture of <see cref="TokenPocketWindow"/>.</summary>
public sealed partial class TokenPocketCanvas : GuildCanvasBase
{
    public const string Movie = "uitokenpocketdialog";
    const string Dialog = "UITokenPocketDialog", Row = "UITokenPocketDialog_slot", Exit = "export_btn_exit", Outer = "m_bgWhite", Inner = "m_bgBlack";
    static readonly StringName NodeName = "TokenPocketCanvas";

    readonly TokenPocketWindow win;
    /// <summary>What it draws (for the scripted runs).</summary>
    public TokenPocketWindow Window => win;
    DrawLayer back, rows;
    Part close;

    public TokenPocketCanvas(TokenPocketWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static Vector2 OuterSize(int rows) => At(TokenPocketWindow.Width, TokenPocketWindow.HeightOf(rows));
    static Vector2 InnerSize(int rows) => At(TokenPocketWindow.InnerWidth, TokenPocketWindow.InnerHeightOf(rows));

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        Own(p, Dialog);
        for (int n = 1; n <= TokenCurrency.Signs.Length; n++) { p.Fitted(Dialog, Outer, 0, OuterSize(n)); p.Fitted(Dialog, Inner, 0, InnerSize(n)); }
        Only(p, Row, TextField);
        Only(p, Row, "icon");
        Rests(p, Exit);
    }

    protected override void Make()
    {
        back = NewLayer();
        rows = NewLayer();
        close = NewPart(Exit, 0, p => DrawPicture(p.Layer, pics.Get(Exit, p.Frame), At(TokenPocketWindow.Close.X, TokenPocketWindow.Close.Y)));
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if (!Filled) d = TokenPocketDirty.All;
        if ((d & TokenPocketDirty.Rows) != 0)
        {
            int n = win.Model.Rows.Count;
            back.Clear();
            DrawPicture(back, pics.Fitted(Dialog, Outer, 0, OuterSize(n)), Vector2.Zero);
            DrawPicture(back, pics.Fitted(Dialog, Inner, 0, InnerSize(n)), At(TokenPocketWindow.InnerX, TokenPocketWindow.InnerY));
            Ground(back, Dialog, Vector2.Zero);
            rows.Clear();
            for (int i = 0; i < n; i++) DrawRow(win.Model.Rows[i], At(TokenPocketWindow.RowX, TokenPocketWindow.RowBox(i).Y));
        }
        Show(close, win.StateOf(new(TokenPocketPart.Close)));
    }

    void DrawRow(in TokenPocketRow r, Vector2 at)
    {
        var icon = Field(Row, "icon");
        DrawBlock(rows, icon, BlockOf(icon, $"<img src='{r.Icon}' vspace='{r.VSpace}'/>"), at);
        One(rows, Field(Row, TextField).Inside, r.Amount, at);
    }
}
