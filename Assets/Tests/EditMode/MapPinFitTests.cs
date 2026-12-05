using System;
using NUnit.Framework;

/// <summary>
/// T-069 step 1: the EditMode contract for the two-pin calibration fit. Every number
/// here traces to a measurement recorded in the task file (T-069 section 3, measured
/// 12/04/2026) or to the decision that fixed the regime (D-21 Q2):
///   - ground truth s = 0.35, theta = 17 deg  -> recovered exactly at 2 pairs
///   - the close-pins blow-up: 36 m baseline recovered s = 4.30 against the 0.35
///     truth - a 12x error (measured 12/04/2026)
///   - the separation guard is the central guard of the 2-pin regime (T-069 section 6)
/// The subject is pure C# (MapPinFit), so no scene, no play mode and no Unity
/// lifecycle is involved - this assembly only exists because UnityEngine.TestRunner
/// is autoReferenced:false and a test assembly cannot reference Assembly-CSharp.
/// </summary>
public class MapPinFitTests
{
    const float TruthScale = 0.35f;
    const float TruthRotationDegrees = 17f;

    /// <summary>Pin B of the measured ground truth: 600 m from pin A along world +X,
    /// placed through the known similarity (s = 0.35, theta = 17 deg).</summary>
    static MapPinPair GroundTruthPinB()
    {
        double radians = TruthRotationDegrees * Math.PI / 180.0;
        return new MapPinPair(
            600f, 0f,
            (float)(0.2 + TruthScale * Math.Cos(radians) * 600.0),
            (float)(0.3 + TruthScale * Math.Sin(radians) * 600.0));
    }

    [Test]
    public void Solve_TwoPairs_Recovers_Measured_GroundTruth()
    {
        // T-069 section 3's verified ground truth. Two distinct pairs determine the
        // 4-DOF similarity exactly, so recovery is exact, not approximate: the 6-pin
        // least-squares run absorbed +/-3 px of authoring slop; 2 pins absorb none.
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();

        var fit = MapPinFit.Solve(a, b, 100f, 1e-4f, 10f, -180f, 180f);

        Assert.IsTrue(fit.Success, fit.FailureReason);
        Assert.AreEqual(TruthScale, fit.Scale, 1e-4);
        Assert.AreEqual(TruthRotationDegrees, fit.RotationDegrees, 1e-3);
    }

    [Test]
    public void Solve_Projects_Both_Pins_Exactly()
    {
        // The exactly-determined solve passes through both correspondences by
        // construction - the pins the designer placed ARE the transform's anchors.
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();
        var fit = MapPinFit.Solve(a, b, 100f, 1e-4f, 10f);

        Assert.IsTrue(fit.Success, fit.FailureReason);

        float x, y;
        Assert.IsTrue(fit.TryProject(a.WorldX, a.WorldZ, out x, out y));
        Assert.AreEqual(a.MapX, x, 1e-5);
        Assert.AreEqual(a.MapY, y, 1e-5);

        Assert.IsTrue(fit.TryProject(b.WorldX, b.WorldZ, out x, out y));
        Assert.AreEqual(b.MapX, x, 1e-4);
        Assert.AreEqual(b.MapY, y, 1e-4);
    }

    [Test]
    public void Project_Inverse_RoundTrips()
    {
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();
        var fit = MapPinFit.Solve(a, b, 100f, 1e-4f, 10f);
        Assert.IsTrue(fit.Success, fit.FailureReason);

        // A point well outside the pin baseline, off-axis in both directions.
        float wx = -321.5f, wz = 97.25f;
        float mx, my;
        Assert.IsTrue(fit.TryProject(wx, wz, out mx, out my));

        float bx, bz;
        Assert.IsTrue(fit.TryInverse(mx, my, out bx, out bz));
        Assert.AreEqual(wx, bx, 0.01);
        Assert.AreEqual(wz, bz, 0.01);
    }

    [Test]
    public void Solve_CoincidentPins_IsRefused_And_NeverReturnsNaN()
    {
        // Two pins on one world spot carry no scale or rotation information; the guard
        // must refuse instead of dividing by a zero baseline.
        var a = new MapPinPair(10f, -20f, 0.4f, 0.6f);
        var b = new MapPinPair(10f, -20f, 0.9f, 0.1f);

        var fit = MapPinFit.Solve(a, b, 100f, 1e-4f, 10f);

        Assert.IsFalse(fit.Success);
        Assert.IsNotNull(fit.FailureReason);
        Assert.IsFalse(float.IsNaN(fit.Scale));
        Assert.IsFalse(float.IsNaN(fit.RotationDegrees));
    }

    [Test]
    public void Solve_ClosePins_Reproduce_Measured_12x_BlowUp()
    {
        // T-069 section 3, measured 12/04/2026: "the same 2 pins 36 m apart instead
        // of ~600 m recover s=4.30 against a truth of 0.35 - a 12x blow-up." Exact
        // arithmetic for that incident: a 36 m world baseline carrying a 154.8 map-unit
        // separation recovers 4.30, which is 12.29x the 0.35 ground truth. Guard OFF
        // on purpose - this test measures the blow-up the shipped guard exists to catch.
        var a = new MapPinPair(0f, 0f, 0f, 0f);
        var b = new MapPinPair(36f, 0f, 154.8f, 0f);

        var fit = MapPinFit.Solve(a, b, 0f, 1e-6f, 1e6f);

        Assert.IsTrue(fit.Success, fit.FailureReason);
        Assert.AreEqual(4.30, fit.Scale, 1e-3);
        Assert.AreEqual(12.29, fit.Scale / TruthScale, 5e-2);
    }

    [Test]
    public void Solve_SeparationGuard_Refuses_The_ClosePair()
    {
        // The same geometry as the blow-up test, guard ON. With exactly 2 pins the fit
        // is fully determined, so that blow-up is a live failure mode, not a degenerate
        // one - the separation threshold is the central guard (T-069 section 6, D-21 Q2).
        var a = new MapPinPair(0f, 0f, 0f, 0f);
        var b = new MapPinPair(36f, 0f, 154.8f, 0f);

        var fit = MapPinFit.Solve(a, b, 100f, 1e-6f, 1e6f);

        Assert.IsFalse(fit.Success);
        // The reason must name the measured separation and the threshold it fell under.
        Assert.IsTrue(fit.FailureReason.Contains("36.0"), "the refusal reason must name it.");
        Assert.IsTrue(fit.FailureReason.Contains("100.0"), "the refusal reason must name it.");
    }

    [Test]
    public void Solve_ScaleOutsideSanityBand_IsRefused()
    {
        // Ground-truth geometry (scale 0.35) against a band that excludes it.
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();

        var fit = MapPinFit.Solve(a, b, 100f, 1.0f, 10f);

        Assert.IsFalse(fit.Success);
        Assert.IsTrue(fit.FailureReason.Contains("scale"), "the refusal reason must name it.");
    }

    [Test]
    public void Solve_RotationOutsideSanityBand_IsRefused()
    {
        // Ground-truth geometry (rotation 17 deg) against a band that excludes it.
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();

        var fit = MapPinFit.Solve(a, b, 100f, 1e-4f, 10f, -10f, 10f);

        Assert.IsFalse(fit.Success);
        Assert.IsTrue(fit.FailureReason.Contains("rotation"), "the refusal reason must name it.");
    }

    [Test]
    public void Solve_InvertedBounds_IsRefused()
    {
        var a = new MapPinPair(0f, 0f, 0.2f, 0.3f);
        var b = GroundTruthPinB();

        var fit = MapPinFit.Solve(a, b, 100f, 10f, 1e-4f);

        Assert.IsFalse(fit.Success);
        Assert.IsTrue(fit.FailureReason.Contains("inverted"), "the refusal reason must name it.");
    }

    [Test]
    public void SimilarityFit_IsExact_At_Pins_And_SmallDrift_Outside_Under_Anisotropy()
    {
        // T-069 sections 3 and 5: normalised art space is anisotropic - Forest's world
        // rectangle is 1074.29 m across x and 1035.82 m across z (read off the dirty
        // Map_Forest.asset on 12/05/2026) - so a similarity cannot be exact everywhere,
        // and must NOT be "fixed" with an affine fit, which would make direction
        // disagree with position. This test pins the accepted behaviour with Forest's
        // real numbers: exact at both pins, ~1% drift out of sample.
        const float forestSpanX = 1074.2888f;
        const float forestSpanZ = 1035.8182f;

        var a = new MapPinPair(0f, 0f, 0.5f, 0.5f);
        var b = new MapPinPair(600f, 0f, 0.5f + 600f / forestSpanX, 0.5f);

        var fit = MapPinFit.Solve(a, b, 100f, 1e-6f, 1e-2f);
        Assert.IsTrue(fit.Success, fit.FailureReason);

        // Out-of-sample point 300 m off the pin baseline in Z.
        float truthY = 0.5f + 300f / forestSpanZ;
        float px, py;
        Assert.IsTrue(fit.TryProject(0f, 300f, out px, out py));

        Assert.AreEqual(0.5f, px, 1e-4);
        float drift = Mathf_Abs(py - truthY);
        Assert.Less(drift, 0.02f, "Forest anisotropy is 3.7%; a similarity drift above 2% of the art would mean the pins are wrong, not the space.");
        Assert.Greater(drift, 0f, "The drift must be real - an isotropic fit through an anisotropic space cannot be exact off-baseline.");
    }

    [Test]
    public void TryProject_On_A_FailedFit_ReturnsFalse()
    {
        // A refused fit projects nothing at all - T-069 section 6: no transform exists.
        var fit = default(MapPinFit);
        float x, y;
        Assert.IsFalse(fit.TryProject(1f, 2f, out x, out y));
        Assert.IsFalse(fit.TryInverse(0.5f, 0.5f, out x, out y));
    }

    static float Mathf_Abs(float v)
    {
        return v < 0f ? -v : v;
    }
}