using System;
using System.Globalization;

/// <summary>
/// One (world, drawing) correspondence for the map fit: a landmark's position in world
/// metres and the hand-placed calibration pin's position on the drawing, normalised
/// 0-1 over the art rect (T-069 section 5). Pure data - no Unity types anywhere in this
/// file, so the EditMode tests run without a scene.
/// </summary>
public struct MapPinPair
{
    public float WorldX;
    public float WorldZ;
    public float MapX;
    public float MapY;

    public MapPinPair(float worldX, float worldZ, float mapX, float mapY)
    {
        WorldX = worldX;
        WorldZ = worldZ;
        MapX = mapX;
        MapY = mapY;
    }
}

/// <summary>
/// T-069: the world-to-drawing similarity solved from EXACTLY TWO hand-placed calibration
/// pins (D-21 Q2). Two distinct point pairs give the 4-DOF similarity (scale, rotation,
/// tx, ty) exactly 4 equations, so the solve is exact and the residual is identically
/// zero - which is why the guards below, not a residual readout, are what keep it safe
/// (T-069 section 6 as amended). The regime's measured failure mode is the close-pins
/// blow-up (12/04/2026: pins 36 m apart recovered scale 4.30 against a truth of 0.35 -
/// a 12x error), so a world separation under the per-area threshold is refused outright,
/// and the solved scale and rotation must land inside a per-area sanity band.
///
/// The math is the complex ratio (p2-p1)/(w2-w1), treating world (X, Z) and map (x, y)
/// as complex planes:
///     scale    = |ratio|              normalised map units per world metre
///     rotation = arg(ratio)           degrees, counter-clockwise
///     map(w)   = ratio * (w - w1) + p1
///
/// Pure C# on purpose - no UnityEngine types - so the EditMode tests exercise the
/// measured ground truth (s = 0.35, theta = 17 deg) and every degenerate case on their
/// own. Mirroring is NOT detectable at 2 pairs (D-21 Q2): a reflected similarity fits
/// them exactly too; the play-mode drill (player arrow vs terrain) is the only mirror
/// check that exists.
/// </summary>
public struct MapPinFit
{
    const float Epsilon = 1e-6f;

    // Written exactly once, in Solve/Fail, before the value is handed back - immutable by
    // convention, not by the language: a readonly field cannot be assigned on a
    // default(T) local outside a constructor (CS0191), and the factory pattern below is
    // the whole point of the type.
    bool success;
    float ratioRe;
    float ratioIm;
    float anchorWorldX;
    float anchorWorldZ;
    float anchorMapX;
    float anchorMapY;
    float separationMetres;
    string failureReason;

    public bool Success => success;

    /// <summary>Why the fit was refused; null on success. The caller's job is to make
    /// this loud (T-069 section 6: LogError and bail, never continue silently).</summary>
    public string FailureReason => success ? null : failureReason;

    /// <summary>Normalised map units per world metre.</summary>
    public float Scale => ScaleOf(ratioRe, ratioIm);

    /// <summary>World-to-drawing rotation in degrees, counter-clockwise.</summary>
    public float RotationDegrees => success ? (float)(Math.Atan2(ratioIm, ratioRe) * (180.0 / Math.PI)) : 0f;

    /// <summary>The two pins' world separation in metres - the number the central guard measures.</summary>
    public float WorldSeparationMetres => separationMetres;

    /// <summary>
    /// Solves the exactly-determined 2-pair similarity, applying the T-069 section 6
    /// guards in order: inverted bounds, coincident pins, minimum world separation,
    /// sanity bounds on the solved scale, sanity bounds on the solved rotation. A
    /// refused fit comes back as Success=false with a reason naming the numbers; it
    /// never throws and never returns NaN.
    /// </summary>
    /// <param name="pinA">First correspondence: landmark world position + hand-placed pin position.</param>
    /// <param name="pinB">Second correspondence.</param>
    /// <param name="minSeparationMetres">Refuse under this world separation. Per area, recorded;
    /// the suggested default (~20% of the area's landmark span) is a starting point to measure,
    /// not a number to trust (D-21 Q2). 0 disables the threshold but NOT the coincident-pin check.</param>
    /// <param name="minScale">Lower sanity bound on the solved scale (per area, from the art's
    /// pixel extent vs the level's world span). Must be &gt; 0.</param>
    /// <param name="maxScale">Upper sanity bound. Must be &gt;= minScale.</param>
    /// <param name="minRotationDegrees">Lower sanity bound on the solved rotation. -180 = unbounded below.</param>
    /// <param name="maxRotationDegrees">Upper sanity bound. +180 = unbounded above.</param>
    public static MapPinFit Solve(
        MapPinPair pinA,
        MapPinPair pinB,
        float minSeparationMetres,
        float minScale,
        float maxScale,
        float minRotationDegrees = -180f,
        float maxRotationDegrees = 180f)
    {
        if (minScale <= 0f || maxScale < minScale)
        {
            return Fail("the sanity band is inverted or non-positive (minScale " + minScale +
                        ", maxScale " + maxScale + ") - the caller's bounds are wrong, not the pins.");
        }

        float dwx = pinB.WorldX - pinA.WorldX;
        float dwz = pinB.WorldZ - pinA.WorldZ;
        float separation = (float)Math.Sqrt(dwx * dwx + dwz * dwz);

        if (separation <= Epsilon)
        {
            return Fail("both pins sit on the same world position (separation " + separation.ToString("F3", CultureInfo.InvariantCulture) +
                        " m) - two pins on one spot carry no scale or rotation information.");
        }

        if (separation < minSeparationMetres)
        {
            return Fail("the two pins are only " + separation.ToString("F1", CultureInfo.InvariantCulture) + " m apart, under the " +
                        minSeparationMetres.ToString("F1", CultureInfo.InvariantCulture) + " m minimum for this area - the exactly-determined 2-pair fit would blow up (measured 12/04/2026: 36 m recovered a 12x scale error). Move a pin to a more distant landmark or re-measure this area's threshold (T-069 section 6).");
        }

        float dmX = pinB.MapX - pinA.MapX;
        float dmY = pinB.MapY - pinA.MapY;

        // Complex ratio (p2 - p1) / (w2 - w1).
        float denom = dwx * dwx + dwz * dwz;
        float re = (dmX * dwx + dmY * dwz) / denom;
        float im = (dmY * dwx - dmX * dwz) / denom;

        float scale = ScaleOf(re, im);
        if (scale < minScale || scale > maxScale)
        {
            return Fail("the solved scale " + scale.ToString("E3", CultureInfo.InvariantCulture) + " is outside this area's sanity band [" +
                        minScale.ToString("E3", CultureInfo.InvariantCulture) + ", " + maxScale.ToString("E3", CultureInfo.InvariantCulture) +
                        "] - the pins and the art disagree about size, which is the blow-up the separation guard exists to catch when it was bypassed.");
        }

        float rotation = (float)(Math.Atan2(im, re) * (180.0 / Math.PI));
        if (rotation < minRotationDegrees || rotation > maxRotationDegrees)
        {
            return Fail("the solved rotation " + rotation.ToString("F2", CultureInfo.InvariantCulture) + " deg is outside this area's sanity band [" +
                        minRotationDegrees.ToString("F1", CultureInfo.InvariantCulture) + ", " + maxRotationDegrees.ToString("F1", CultureInfo.InvariantCulture) +
                        "] - check that neither pin is mirrored or sitting on the wrong landmark.");
        }

        MapPinFit fit = default(MapPinFit);
        fit.success = true;
        fit.ratioRe = re;
        fit.ratioIm = im;
        fit.anchorWorldX = pinA.WorldX;
        fit.anchorWorldZ = pinA.WorldZ;
        fit.anchorMapX = pinA.MapX;
        fit.anchorMapY = pinA.MapY;
        fit.separationMetres = separation;
        fit.failureReason = null;
        return fit;
    }

    /// <summary>World XZ to the normalised 0-1 drawing space. False when the fit failed -
    /// a failed fit projects nothing (T-069 section 6: no transform exists).</summary>
    public bool TryProject(float worldX, float worldZ, out float mapX, out float mapY)
    {
        if (!success)
        {
            mapX = 0f;
            mapY = 0f;
            return false;
        }

        float dx = worldX - anchorWorldX;
        float dz = worldZ - anchorWorldZ;
        mapX = ratioRe * dx - ratioIm * dz + anchorMapX;
        mapY = ratioIm * dx + ratioRe * dz + anchorMapY;
        return true;
    }

    /// <summary>Normalised 0-1 drawing space back to world XZ - the exact inverse, for the
    /// debug overlay and any future residual tooling. False when the fit failed.</summary>
    public bool TryInverse(float mapX, float mapY, out float worldX, out float worldZ)
    {
        if (!success)
        {
            worldX = 0f;
            worldZ = 0f;
            return false;
        }

        float denom = ratioRe * ratioRe + ratioIm * ratioIm;
        if (denom <= Epsilon * Epsilon)
        {
            worldX = 0f;
            worldZ = 0f;
            return false;
        }

        float qx = mapX - anchorMapX;
        float qy = mapY - anchorMapY;
        worldX = anchorWorldX + (qx * ratioRe + qy * ratioIm) / denom;
        worldZ = anchorWorldZ + (qy * ratioRe - qx * ratioIm) / denom;
        return true;
    }

    static float ScaleOf(float re, float im)
    {
        return (float)Math.Sqrt(re * re + im * im);
    }

    static MapPinFit Fail(string reason)
    {
        MapPinFit fit = default(MapPinFit);
        fit.success = false;
        fit.separationMetres = 0f;
        fit.failureReason = reason;
        return fit;
    }
}