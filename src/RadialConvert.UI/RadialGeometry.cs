using System.Windows;
using System.Windows.Media;

namespace RadialConvert.UI;

public readonly record struct SectorArc(
    double StartDeg,
    double EndDeg,
    double InnerRadius,
    double OuterRadius)
{
    public double MidDeg => (StartDeg + EndDeg) * 0.5;
    public double SweepDeg => EndDeg - StartDeg;
}

public static class RadialGeometry
{
    /// <summary>
    /// Builds a soft-cornered annular "liquid petal" PathGeometry (0 deg = top / 12 o'clock, increasing clockwise).
    /// </summary>
    public static PathGeometry BuildSectorGeometry(
        Point center,
        double innerRadius,
        double outerRadius,
        double startDeg,
        double endDeg,
        double gapPx = 4.5,
        double cornerRadius = 11.0)
    {
        var sweep = endDeg - startDeg;
        if (sweep <= 0.5 || outerRadius <= innerRadius + 2)
        {
            return new PathGeometry();
        }

        // Convert linear pixel gap into angular trim at mid-radius so sector gaps appear uniform.
        var midR = (innerRadius + outerRadius) * 0.5;
        var halfGapDeg = gapPx > 0 && midR > 1 ? (gapPx / (2.0 * midR)) * (180.0 / Math.PI) : 0;
        if (halfGapDeg * 2 >= sweep - 2.0)
        {
            halfGapDeg = 0;
        }

        var a0 = startDeg + halfGapDeg;
        var a1 = endDeg - halfGapDeg;
        var effectiveSweep = a1 - a0;

        var radialHeight = outerRadius - innerRadius;
        var innerArcLength = effectiveSweep * (Math.PI / 180.0) * innerRadius;
        var r = Math.Min(cornerRadius, Math.Min(radialHeight * 0.42, innerArcLength * 0.38));

        var figure = new PathFigure
        {
            IsClosed = true,
            IsFilled = true
        };

        if (r < 1.5)
        {
            var isLargeArc = effectiveSweep > 180.0;
            var pOuterStart = PointOnCircle(center, outerRadius, a0);
            var pOuterEnd = PointOnCircle(center, outerRadius, a1);
            var pInnerEnd = PointOnCircle(center, innerRadius, a1);
            var pInnerStart = PointOnCircle(center, innerRadius, a0);

            figure.StartPoint = pOuterStart;
            figure.Segments.Add(new ArcSegment(pOuterEnd, new Size(outerRadius, outerRadius), 0, isLargeArc, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(pInnerEnd, true));
            figure.Segments.Add(new ArcSegment(pInnerStart, new Size(innerRadius, innerRadius), 0, isLargeArc, SweepDirection.Counterclockwise, true));
        }
        else
        {
            var dOut = (r / outerRadius) * (180.0 / Math.PI);
            var dIn = (r / innerRadius) * (180.0 / Math.PI);

            var pLeftOuterIn = PointOnCircle(center, outerRadius - r, a0);
            var pTopLeft = PointOnCircle(center, outerRadius, a0 + dOut);
            var pTopRight = PointOnCircle(center, outerRadius, a1 - dOut);
            var pRightOuterIn = PointOnCircle(center, outerRadius - r, a1);

            var pRightInnerOut = PointOnCircle(center, innerRadius + r, a1);
            var pBottomRight = PointOnCircle(center, innerRadius, a1 - dIn);
            var pBottomLeft = PointOnCircle(center, innerRadius, a0 + dIn);
            var pLeftInnerOut = PointOnCircle(center, innerRadius + r, a0);

            var outerLarge = (a1 - dOut) - (a0 + dOut) > 180.0;
            var innerLarge = (a1 - dIn) - (a0 + dIn) > 180.0;
            var cornerSize = new Size(r, r);

            figure.StartPoint = pLeftOuterIn;
            figure.Segments.Add(new ArcSegment(pTopLeft, cornerSize, 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new ArcSegment(pTopRight, new Size(outerRadius, outerRadius), 0, outerLarge, SweepDirection.Clockwise, true));
            figure.Segments.Add(new ArcSegment(pRightOuterIn, cornerSize, 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(pRightInnerOut, true));
            figure.Segments.Add(new ArcSegment(pBottomRight, cornerSize, 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new ArcSegment(pBottomLeft, new Size(innerRadius, innerRadius), 0, innerLarge, SweepDirection.Counterclockwise, true));
            figure.Segments.Add(new ArcSegment(pLeftInnerOut, cornerSize, 0, false, SweepDirection.Clockwise, true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    public static Point PointOnCircle(Point center, double radius, double angleDeg)
    {
        var rad = (angleDeg - 90.0) * Math.PI / 180.0;
        return new Point(
            center.X + radius * Math.Cos(rad),
            center.Y + radius * Math.Sin(rad));
    }

    public static double AngleFromCenter(Point center, Point point)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        var deg = Math.Atan2(dy, dx) * 180.0 / Math.PI + 90.0;
        deg %= 360.0;
        if (deg < 0) deg += 360.0;
        return deg;
    }

    public static bool IsAngleInSector(double angleDeg, double startDeg, double endDeg)
    {
        var a = NormalizeDeg(angleDeg);
        var s = NormalizeDeg(startDeg);
        var sweep = endDeg - startDeg;
        var delta = (a - s + 360.0) % 360.0;
        return delta >= 0 && delta <= sweep;
    }

    public static List<SectorArc> ComputeOuterFanArcs(
        SectorArc parentArc,
        int itemCount,
        double innerRadius,
        double outerRadius)
    {
        var result = new List<SectorArc>(itemCount);
        if (itemCount <= 0) return result;

        const double minSliceDeg = 35.0;
        var desiredSweep = Math.Max(parentArc.SweepDeg * 1.18, itemCount * minSliceDeg);
        var totalSweep = Math.Min(218.0, desiredSweep);
        var sliceSweep = totalSweep / itemCount;
        var start = parentArc.MidDeg - totalSweep * 0.5;

        for (var i = 0; i < itemCount; i++)
        {
            result.Add(new SectorArc(
                start + i * sliceSweep,
                start + (i + 1) * sliceSweep,
                innerRadius,
                outerRadius));
        }

        return result;
    }

    private static double NormalizeDeg(double deg)
    {
        var res = deg % 360.0;
        return res < 0 ? res + 360.0 : res;
    }
}
