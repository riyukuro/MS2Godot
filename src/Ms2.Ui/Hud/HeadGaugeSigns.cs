namespace Ms2.Ui.Hud;

/// <summary>A shield gauge over a head as <see cref="ShieldBarController"/> works it, drawn without the movie. What each member does to
/// the picture is what the movie's clip shows after the same call.</summary>
public interface IShieldSign
{
    void SetVisible(bool visible);
    /// <summary>Moves it over the other actors' gauges (the local player's), or back among them.</summary>
    void SetUpper(bool upper);
    /// <summary>open(cur, max): it comes up with the bar at that share. Gives the bar's width then, rounded up.</summary>
    int Open(long cur, long max);
    /// <summary>m_shield "_hide": it goes.</summary>
    void Close();
    /// <summary>The bar at <paramref name="width"/>, and the flash of m_gauge's "defence".</summary>
    void Defend(int width);
    /// <summary>The whole width, rounded up.</summary>
    int Width { get; }
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

/// <summary>The stamina hexagon beside the own name as <see cref="EpProgressController"/> works it, drawn without the movie.</summary>
public interface IEpSign
{
    void SetVisible(bool visible);
    void SetEp(uint old, uint ep, uint max);
    /// <summary>The whole width, rounded up.</summary>
    int Width { get; }
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
}

/// <summary>The taming gauge over a field pet as <see cref="TamingBarController"/> works it, drawn without the movie.</summary>
public interface ITamingSign
{
    void SetVisible(bool visible);
    /// <summary>Moves it over the other pets' gauges (the local player's), or back among them.</summary>
    void SetUpper(bool upper);
    /// <summary>open(cur, max, rank): the bar at that share, in the pet's grade. Gives the full bar's width.</summary>
    float Open(long cur, long max, int rank);
    /// <summary>The bar at <paramref name="width"/>.</summary>
    void SetWidth(int width);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}
