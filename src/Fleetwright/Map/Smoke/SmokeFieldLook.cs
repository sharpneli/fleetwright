using System.Globalization;

namespace Fleetwright.Map.Smoke;

/// <summary>The smoke field's drawing's knobs (docs/battle/smoke.md Z5), one place, set through <c>-smokelook=</c> for
/// side-by-side captures: drawn or not, a gain on its opacity (1: what blocks sight, exactly), whether the world view
/// lifts it its height up the screen (the effects camera), the column depth its quads reach out to, and its grain.</summary>
public static class SmokeFieldLook
{
    public static bool On = true;
    public static double Gain = 1;
    public static bool Lift = true;
    public static double EdgeTau = 0.005;

    /// <summary>The grain's gain (docs/battle/smoke.md Z5d): the noise's spread about 1 on each puff's τ (0: plain).</summary>
    public static double Grain = 0.6;

    /// <summary>The world view's look (docs/visuals/hits-and-fires.md V2): the billows' gain, finer than the puffs; the
    /// relief's, its thickness lit from the sun's side; its shadow's strength on the sea and the decks.</summary>
    public static double Billow = 0.8, Relief = 0.8, Shadow = 0.3;

    /// <summary>How far the eddies' curl pushes the smoke as drawn (V3, flow.glsl): in an eddy's size, a unit of the noise's
    /// slope (0: none; at 0.12 it was marbled ink).</summary>
    public static double Curl = 0.03;

    /// <summary>The share of the smoke left out over a ship drawn as herself, so she reads through it (0: as thick as it
    /// is; 0.6 the user's pick, 2026-12-24), and how far off her hull that fades out, m. The drawing's alone: what blocks sight is the sim's.</summary>
    public static double Clear = 0.6, ClearEdgeM = 14;

    /// <summary>Which passes run: 1 the accumulation, 2 the resolve.</summary>
    public static int Parts = 3;

    /// <summary>Stirred and lit at half resolution and laid over the scene (V11), or at every pixel of it.</summary>
    public static bool Half = true;

    /// <summary>Only the smoke the view can show is sent to the GPU and drawn (<see cref="SmokeOnScreen"/>), or all of the world's.</summary>
    public static bool Cull = true;

    /// <summary>The most levels drawn into (1: every puff into the half-resolution level, at its cost).</summary>
    public static int Levels = 10;

    public static bool Set(string kv)
    {
        var p = kv.Split(':');
        if (p.Length != 2 || !double.TryParse(p[1], CultureInfo.InvariantCulture, out double v))
            return false;
        switch (p[0])
        {
            case "on": On = v != 0; break;
            case "gain": Gain = Math.Max(v, 0); break;
            case "lift": Lift = v != 0; break;
            case "edge": EdgeTau = Math.Clamp(v, 1e-4, 0.5); break;
            case "grain": Grain = Math.Clamp(v, 0, 2); break;
            case "billow": Billow = Math.Clamp(v, 0, 2); break;
            case "curl": Curl = Math.Clamp(v, 0, 1); break;
            case "turn": SmokeFieldRenderer.EddyTurn = Math.Clamp(v, 0, 1); break;
            case "life": SmokeLayers.LifeS = Math.Max(v, 1); break;
            case "seen": SmokeLayers.LeastSeenS = Math.Max(v, 0); break;
            case "relief": Relief = Math.Clamp(v, 0, 3); break;
            case "shadow": Shadow = Math.Clamp(v, 0, 1); break;
            case "clear": Clear = Math.Clamp(v, 0, 1); break;
            case "clearedge": ClearEdgeM = Math.Max(v, 1); break;
            case "parts": Parts = (int)v; break;
            case "levels": Levels = Math.Clamp((int)v, 1, 10); break;
            case "half": Half = v != 0; break;
            case "cull": Cull = v != 0; break;
            default: return false;
        }
        return true;
    }

    public const string Knobs = "on, gain, lift, edge, grain, billow, curl, turn (the eddies' turning, radians a second), life and seen (the pattern's layers' lives: s of the world's, and at least on the screen), relief, shadow, clear (the share left out over ships), clearedge, parts (1 accumulate, 2 resolve), levels, half (lit at half resolution), cull (0: the whole world's smoke drawn, on the screen or not)";
}
