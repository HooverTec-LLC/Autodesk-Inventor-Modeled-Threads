// Geometry engine: turns threaded cylinder/cone faces into real helical cuts.
// Written for the C# 5 compiler that ships with Windows, so no SDK is needed to build it.
// All lengths are centimetres (Inventor's internal unit) unless a name says otherwise.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Inventor;

namespace ModeledThreads
{
    public class ThreadException : Exception { public ThreadException(string m) : base(m) { } }

    public class ThreadSpec
    {
        public string Type = "", Designation = "", Class = "";
        public bool Internal, RightHanded = true, Tapered;
        public double Pitch, MajorR, PitchR, MinorR, Height, Angle = 60;

        public static ThreadSpec FromInfo(ThreadInfo info)
        {
            var s = new ThreadSpec();
            s.Type = info.ThreadType; s.Designation = info.ThreadDesignation;
            s.Internal = info.Internal; s.RightHanded = info.RightHanded;
            s.Angle = DefaultAngle(s.Type);
            double u = info.Metric ? 0.1 : 2.54;
            var taper = info as TaperedThreadInfo;
            var std = info as StandardThreadInfo;
            if (std == null && taper != null)
            {
                s.Tapered = true;
                s.Pitch = taper.Pitch * u;
                s.Height = Num(taper.ThreadHeight) * u;
                if (!(s.Height > 0.3 * s.Pitch && s.Height < s.Pitch)) s.Height = (s.Angle < 58 ? 0.64 : 0.8) * s.Pitch;
                return s;
            }
            if (std == null) throw new ThreadException("Unrecognised thread data for " + s.Designation + ".");
            s.Class = std.Class; s.Pitch = std.Pitch * u;
            // Root on the basic size, flanks at mid-tolerance pitch diameter, so the class of fit is respected.
            double major = s.Internal ? First(std.MajorDiameterMin, std.MajorDiameterMax) : Mean(std.MajorDiameterMax, std.MajorDiameterMin);
            s.MajorR = major * u / 2;
            s.PitchR = Mean(std.PitchDiameterMax, std.PitchDiameterMin) * u / 2;
            s.MinorR = Mean(std.MinorDiameterMax, std.MinorDiameterMin) * u / 2;
            if (!(s.Pitch > 0) || !(s.PitchR > 0)) throw new ThreadException("Inventor's thread table has no pitch data for " + s.Designation + ".");
            if (!(s.MajorR > 0)) s.MajorR = s.PitchR + 0.325 * s.Pitch;
            if (!(s.MinorR > 0)) s.MinorR = s.PitchR - (s.Internal ? 0.217 : 0.29) * s.Pitch;
            return s;
        }

        // The thread table does not store the flank angle, so it is inferred from the family name.
        public static double DefaultAngle(string type)
        {
            string t = (type ?? "").ToUpperInvariant();
            if (t.Contains("TRAPEZ")) return 30;
            if (t.Contains("ACME")) return 29;
            if (t.Contains("NPT")) return 60;
            if (t.Contains("DIN TAPER")) return 60;
            if (t.Contains("PIPE") || t.Contains("BSP") || t.Contains("WHITWORTH") || t.Contains("ISO TAPER") || t.Contains("JIS TAPER")) return 55;
            return 60;
        }

        static double Num(object o)
        {
            if (o == null) return double.NaN;
            if (o is double) return (double)o;
            double d;
            return double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN;
        }
        static double First(object a, object b) { double x = Num(a); return x > 0 ? x : Num(b); }
        static double Mean(object a, object b)
        {
            double x = Num(a), y = Num(b);
            if (x > 0 && y > 0) return (x + y) / 2;
            return x > 0 ? x : y;
        }
    }

    public class ThreadOptions
    {
        public double Clearance;        // extra radial clearance (3D printing)
        public double Length;           // 0 = depth stored in the hole/thread, otherwise full length
        public bool Flip;               // start from the other end
        public double AngleOverride;    // 0 = by thread family
        public bool Chamfer, Undercut;  // external only
        public double UndercutWidth;    // 0 = 3 x pitch
        public ThreadOptions Copy() { return (ThreadOptions)MemberwiseClone(); }
    }

    /// <summary>One run of thread: a cylinder or cone, possibly split over several faces.</summary>
    public class Target
    {
        public List<Face> Faces = new List<Face>();
        public ThreadInfo Info;         // null when the face carries no Inventor thread
        public ThreadSpec Spec;
        public double[] O, A;           // point on the axis, unit axis
        public double Z0, Z1;           // extent along A
        public double R0, Slope;        // radius = R0 + Slope*z
        public bool Internal;
        public double RadiusAt(double z) { return R0 + Slope * z; }
        public double[] At(double z) { return V.Add(O, V.Mul(A, z)); }
        public bool Conical { get { return Math.Abs(Slope) > 1e-6; } }
        public string Label { get { return Spec == null ? "unthreaded" : (Spec.Designation + (Spec.Class == "" ? "" : " - " + Spec.Class) + (Spec.RightHanded ? "" : " LH")); } }
    }

    public class Built
    {
        public CoilFeature Coil; public Target Target; public ThreadSpec Spec;
        public double Start, Revolutions; public double[] Radial; public bool OpenStart, OpenEnd, Associative;
    }

    static class V
    {
        public static double[] Of(Point p) { return new[] { p.X, p.Y, p.Z }; }
        public static double[] Of(UnitVector p) { return new[] { p.X, p.Y, p.Z }; }
        public static double[] Of(Vector p) { return new[] { p.X, p.Y, p.Z }; }
        public static double[] Add(double[] a, double[] b) { return new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] }; }
        public static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        public static double[] Mul(double[] a, double k) { return new[] { a[0] * k, a[1] * k, a[2] * k }; }
        public static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        public static double Len(double[] a) { return Math.Sqrt(Dot(a, a)); }
        public static double[] Unit(double[] a) { return Mul(a, 1 / Len(a)); }
        public static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        public static double[] Perp(double[] a) { return Unit(Cross(a, Math.Abs(a[0]) < 0.8 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 })); }
        public static double Off(double[] p, double[] o, double[] a) { var d = Sub(p, o); return Len(Sub(d, Mul(a, Dot(d, a)))); }
    }

    public class ThreadEngine
    {
        public const string AttrSet = "ModeledThreads";
        const double Eps = 1e-4;
        readonly Application app; readonly PartDocument doc; readonly PartComponentDefinition cd; readonly TransientGeometry tg;

        public ThreadEngine(Application app, PartDocument doc)
        { this.app = app; this.doc = doc; cd = doc.ComponentDefinition; tg = app.TransientGeometry; }

        // ---------------------------------------------------------------- finding threads

        public static bool IsRound(Face f)
        { return f.SurfaceType == SurfaceTypeEnum.kCylinderSurface || f.SurfaceType == SurfaceTypeEnum.kConeSurface; }

        static ThreadInfo InfoOf(Face f)
        {
            try { var e = f.ThreadInfos; if (e != null && e.Count > 0) return e[1] as ThreadInfo; } catch { }
            return null;
        }

        public List<Face> AllThreadedFaces()
        {
            var r = new List<Face>();
            foreach (SurfaceBody b in cd.SurfaceBodies) foreach (Face f in b.Faces) if (IsRound(f) && InfoOf(f) != null) r.Add(f);
            return r;
        }

        public Target Measure(Face f)
        {
            var t = new Target();
            t.Faces.Add(f);
            if (f.SurfaceType == SurfaceTypeEnum.kCylinderSurface)
            {
                var c = (Cylinder)f.Geometry; t.O = V.Of(c.BasePoint); t.A = V.Of(c.AxisVector); t.R0 = c.Radius;
            }
            else if (f.SurfaceType == SurfaceTypeEnum.kConeSurface)
            {
                var c = (Cone)f.Geometry; t.O = V.Of(c.BasePoint); t.A = V.Of(c.AxisVector); t.R0 = c.Radius;
                t.Slope = Math.Tan(c.HalfAngle) * (c.IsExpanding ? 1 : -1);
            }
            else throw new ThreadException("Pick a cylindrical or tapered face.");
            t.A = V.Unit(t.A);
            t.Z0 = double.MaxValue; t.Z1 = double.MinValue;
            foreach (Edge e in f.Edges)
            {
                var ev = e.Evaluator; double p0, p1; ev.GetParamExtents(out p0, out p1);
                const int n = 24; var prm = new double[n + 1]; for (int i = 0; i <= n; i++) prm[i] = p0 + (p1 - p0) * i / n;
                var pts = new double[3 * (n + 1)]; ev.GetPointAtParam(ref prm, ref pts);
                for (int i = 0; i <= n; i++)
                {
                    double z = V.Dot(V.Sub(new[] { pts[3 * i], pts[3 * i + 1], pts[3 * i + 2] }, t.O), t.A);
                    t.Z0 = Math.Min(t.Z0, z); t.Z1 = Math.Max(t.Z1, z);
                }
            }
            t.Info = InfoOf(f);
            if (t.Info != null) { t.Spec = ThreadSpec.FromInfo(t.Info); t.Internal = t.Info.Internal; }
            else t.Internal = IsHole(f, t);
            return t;
        }

        // A face is a hole when the material lies outside its radius.
        static bool IsHole(Face f, Target t)
        {
            var p = V.Of(f.PointOnFace); double z = V.Dot(V.Sub(p, t.O), t.A); var c = t.At(z); var rad = V.Unit(V.Sub(p, c));
            double d = Math.Min(0.002, t.RadiusAt(z) * 0.02);
            bool outer = Inside(f.SurfaceBody, V.Add(p, V.Mul(rad, d))), inner = Inside(f.SurfaceBody, V.Sub(p, V.Mul(rad, d)));
            return outer && !inner;
        }

        static bool Inside(SurfaceBody b, double[] p) { return b.get_IsPointInside(ref p, true) == ContainmentEnum.kInsideContainment; }

        static bool Coaxial(Target a, Target b)
        { return Math.Abs(V.Dot(a.A, b.A)) > 1 - 1e-8 && V.Off(b.O, a.O, a.A) < Eps; }

        /// <summary>Groups faces that belong to one thread, e.g. a hole split by a cross-hole or a slot.</summary>
        public List<Target> Group(IEnumerable<Face> faces)
        {
            var all = new List<Target>(); var seen = new HashSet<int>();
            foreach (var f in faces) if (seen.Add(f.TransientKey) || !all.Any(t => t.Faces.Any(g => ReferenceEquals(g, f)))) all.Add(Measure(f));
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = 0; i < all.Count && !merged; i++) for (int j = i + 1; j < all.Count && !merged; j++)
                    {
                        Target a = all[i], b = all[j];
                        if (a.Internal != b.Internal || !Coaxial(a, b)) continue;
                        double s = Math.Sign(V.Dot(a.A, b.A)), off = V.Dot(V.Sub(b.O, a.O), a.A);
                        double z0 = off + (s > 0 ? b.Z0 : -b.Z1), z1 = off + (s > 0 ? b.Z1 : -b.Z0);
                        if (Math.Abs(b.RadiusAt(0) - a.RadiusAt(off)) > Eps || Math.Abs(a.Slope - s * b.Slope) > 1e-5) continue;
                        if ((a.Spec == null) != (b.Spec == null) || (a.Spec != null && a.Spec.Designation != b.Spec.Designation)) continue;
                        double g0 = Math.Min(a.Z1, z1), g1 = Math.Max(a.Z0, z0);   // gap g0..g1 when g1 > g0
                        if (g1 - g0 > Eps)
                        {
                            if (!a.Internal) continue;
                            bool solid = false;
                            for (int k = 1; k < 8; k++) if (Inside(a.Faces[0].SurfaceBody, a.At(g0 + (g1 - g0) * k / 8))) solid = true;
                            if (solid) continue;
                        }
                        a.Z0 = Math.Min(a.Z0, z0); a.Z1 = Math.Max(a.Z1, z1); a.Faces.AddRange(b.Faces); all.RemoveAt(j); merged = true;
                    }
            }
            return all;
        }

        // True when a ring just past the end is all air, so the cutter can run out through it.
        bool Open(Target t, double zEnd, int sign, double pitch)
        {
            double r = t.RadiusAt(zEnd) + (t.Internal ? 1 : -1) * 0.25 * pitch;
            double[] x = V.Perp(t.A), y = V.Cross(t.A, x);
            foreach (double k in new[] { 0.25, 0.75, 1.25 }) for (int i = 0; i < 12; i++)
                {
                    double th = i * Math.PI / 6;
                    var p = V.Add(t.At(zEnd + sign * k * pitch), V.Add(V.Mul(x, r * Math.Cos(th)), V.Mul(y, r * Math.Sin(th))));
                    if (Inside(t.Faces[0].SurfaceBody, p)) return false;
                }
            return true;
        }

        // Re-expresses the target so z=0 is the thread start and +z runs along the thread.
        void Orient(Target t, ThreadSpec s, bool flip, out double depth)
        {
            depth = 0; bool fromTop;
            double baseZ = double.NaN;
            if (t.Info != null)
            {
                try
                {
                    // A patterned or multi-point hole lists every start point, so take the one on this axis.
                    foreach (object o in t.Info.ThreadBasePoints)
                    { var bp = o as Point; if (bp != null && V.Off(V.Of(bp), t.O, t.A) < 1e-3) { baseZ = V.Dot(V.Sub(V.Of(bp), t.O), t.A); break; } }
                    var d = V.Of(t.Info.ThreadDirection);
                    if (!double.IsNaN(baseZ) && !t.Info.FullThreadDepth) depth = V.Len(d);
                }
                catch { baseZ = double.NaN; }
            }
            if (!double.IsNaN(baseZ)) fromTop = Math.Abs(baseZ - t.Z1) < Math.Abs(baseZ - t.Z0);
            else fromTop = Open(t, t.Z1, 1, s.Pitch) || !Open(t, t.Z0, -1, s.Pitch);
            if (flip) { fromTop = !fromTop; baseZ = double.NaN; }
            double start = fromTop ? t.Z1 : t.Z0, len = t.Z1 - t.Z0, sg = fromTop ? -1 : 1;
            // Depth is quoted from the placement face; a countersink or counterbore uses some of it up.
            if (depth > 0 && !double.IsNaN(baseZ)) depth -= Math.Max(0, sg * (start - baseZ));
            t.O = t.At(start); t.A = V.Mul(t.A, sg); t.R0 = t.R0 + t.Slope * start; t.Slope *= sg; t.Z0 = 0; t.Z1 = len;
        }

        // ---------------------------------------------------------------- profile

        class Profile6 { public double RIn, ROut, HwIn, HwOut; }

        // Half-width of the groove follows from the pitch line, where groove and ridge are both P/2 wide.
        static Profile6 Shape(Target t, ThreadSpec s, ThreadOptions o, double z)
        {
            double P = s.Pitch, tan = Math.Tan((o.AngleOverride > 0 ? o.AngleOverride : s.Angle) * Math.PI / 360);
            double rs = t.RadiusAt(z), c = o.Clearance, sg = t.Internal ? 1 : -1;
            double rp, root;
            if (s.Tapered) { rp = rs + sg * s.Height / 2; root = rs + sg * s.Height; }
            else { rp = s.PitchR; root = t.Internal ? s.MajorR : s.MinorR; }
            rp += sg * c; root += sg * c;
            Func<double, double> hw = r => P / 4 - sg * (r - rp) * tan - (s.Tapered ? 0.015 * P : 0);
            if (hw(root) < 0.02 * P) root = rp + sg * (0.23 * P) / tan;      // flanks meet before the root: stop at a small flat
            double depth = sg * (root - rs), cap = 0.49 * P;
            string what = s.Designation;
            if (depth < 0.1 * P)
                throw new ThreadException(t.Internal
                    ? string.Format("The hole is too large to cut {0}: it is {1:0.###} mm across and the thread only reaches {2:0.###} mm. If this is a tapped hole, set Document Settings > Modeling > Tapped Hole Diameter to Minor or Tap Drill.", what, rs * 20, root * 20)
                    : string.Format("The shaft is too small for {0}: it is {1:0.###} mm across and the thread root is {2:0.###} mm.", what, rs * 20, root * 20));
            double room = (cap - hw(rs)) / tan;
            if (room < 0.012 * P)
                throw new ThreadException(string.Format("{0} leaves no crest on a {1:0.###} mm {2}. Check the size{3}.", what, rs * 20, t.Internal ? "hole" : "shaft", c > 0 ? " or reduce the clearance" : ""));
            double surf = rs - sg * Math.Min(room, 0.1 * P);
            var p = new Profile6();
            if (t.Internal) { p.RIn = surf; p.ROut = root; } else { p.RIn = root; p.ROut = surf; }
            p.HwIn = hw(p.RIn); p.HwOut = hw(p.ROut);
            if (p.RIn <= 0.02 * P) throw new ThreadException(what + " is too coarse for this diameter.");
            return p;
        }

        class Run { public double Zc, Revs, Taper; public bool OpenStart, OpenEnd; public Profile6 Prof; }

        Run Plan(Target t, ThreadSpec s, ThreadOptions o)
        {
            double depth; Orient(t, s, o.Flip, out depth);
            if (o.Length > 0) depth = o.Length;
            var r = new Run(); double P = s.Pitch, L = t.Z1;
            r.OpenStart = Open(t, 0, -1, P); r.OpenEnd = Open(t, L, 1, P);
            r.Zc = r.OpenStart ? -P : P / 2;
            double end = r.OpenEnd ? L + P : L - P / 2;
            if (depth > 0 && depth < L - 1e-6) end = Math.Min(end, depth);
            r.Revs = (end - r.Zc) / P;
            if (r.Revs < 0.5) throw new ThreadException(s.Designation + ": the threaded length is shorter than one pitch.");
            r.Prof = Shape(t, s, o, r.Zc);
            r.Taper = Math.Atan(t.Slope);
            return r;
        }

        // ---------------------------------------------------------------- features

        static bool Try(Action a) { try { a(); return true; } catch { return false; } }

        WorkPlane AxialPlane(WorkAxis ax, WorkPoint wp, Target t, List<object> made)
        {
            WorkPlane w = null;
            for (int i = 1; i <= 3 && w == null; i++)      // origin planes parallel to the axis
            {
                var pl = cd.WorkPlanes[i]; if (Math.Abs(V.Dot(V.Of(pl.Plane.Normal), t.A)) > 1e-7) continue;
                Try(() => w = cd.WorkPlanes.AddByLinePlaneAndAngle(ax, pl, "0 deg", false));
            }
            if (w == null && V.Off(new double[] { 0, 0, 0 }, t.O, t.A) > 1e-3) 
            {
                // Skew hole: span a plane with a second line from the start point to the part origin.
                WorkAxis to = null;
                if (Try(() => to = cd.WorkAxes.AddByTwoPoints(wp, cd.WorkPoints[1], false)) && to != null)
                {
                    to.Visible = false;
                    if (Try(() => w = cd.WorkPlanes.AddByTwoLines(ax, to, false)) && w != null) { made.Add(to); Name(to, "Thread plane guide"); }
                    else { w = null; Try(() => to.Delete()); }
                }
            }
            if (w == null)
            {
                var x = V.Perp(t.A);
                w = cd.WorkPlanes.AddFixed(Pt(t.O), tg.CreateUnitVector(t.A[0], t.A[1], t.A[2]), tg.CreateUnitVector(x[0], x[1], x[2]), false);
            }
            w.Visible = false; made.Add(w); return w;
        }

        Point Pt(double[] p) { return tg.CreatePoint(p[0], p[1], p[2]); }

        // A point on the axis at the thread start, tied to the start face or edge where there is one.
        WorkPoint StartPoint(Target t, WorkAxis ax, List<object> made, out bool associative)
        {
            WorkPoint w = null;
            Func<WorkPoint, bool> good = p => V.Len(V.Sub(V.Of(p.Point), t.O)) < 1e-4;
            foreach (var f in t.Faces) foreach (Edge e in f.Edges)
                {
                    if (w != null || e.GeometryType != CurveTypeEnum.kCircleCurve) continue;
                    if (V.Len(V.Sub(V.Of(((Circle)e.Geometry).Center), t.O)) > 1e-4) continue;
                    foreach (Face n in e.Faces)
                    {
                        if (w != null || n.SurfaceType != SurfaceTypeEnum.kPlaneSurface) continue;
                        WorkPoint c = null; if (Try(() => c = cd.WorkPoints.AddByCurveAndEntity(ax, n, Type.Missing, false)) && c != null) { if (good(c)) w = c; else Try(() => c.Delete()); }
                    }
                    if (w == null)
                    {
                        WorkPoint c = null; var col = app.TransientObjects.CreateEdgeCollection(); col.Add(e);
                        if (Try(() => c = cd.WorkPoints.AddAtCentroid(col, false)) && c != null) { if (good(c)) w = c; else Try(() => c.Delete()); }
                    }
                }
            associative = w != null;
            if (w == null) w = cd.WorkPoints.AddFixed(Pt(t.O), false);
            w.Visible = false; made.Add(w); return w;
        }

        // Closed profile drawn from (z, r) pairs and dimensioned from the start point and axis.
        PlanarSketch Draw(WorkPlane pl, WorkAxis ax, WorkPoint wp, Target t, double[][] zr, List<object> made, out double[] radial)
        {
            var sk = cd.Sketches.AddWithOrientation(pl, ax, true, true, wp, false); made.Add(sk);
            // Pick the in-plane radial direction from the sketch itself.
            var o2 = sk.ModelToSketchSpace(Pt(t.O));
            var up = sk.SketchToModelSpace(tg.CreatePoint2d(o2.X, o2.Y + 1)); radial = V.Unit(V.Sub(V.Of(up), t.O));
            var rad = radial;
            Func<double, double, Point2d> at = (z, r) => sk.ModelToSketchSpace(Pt(V.Add(t.At(z), V.Mul(rad, r))));
            var axl = (SketchLine)sk.AddByProjectingEntity(ax); var org = (SketchPoint)sk.AddByProjectingEntity(wp);
            int n = zr.Length; var ln = new SketchLine[n];
            ln[0] = sk.SketchLines.AddByTwoPoints(at(zr[0][0], zr[0][1]), at(zr[1][0], zr[1][1]));
            for (int i = 1; i < n - 1; i++) ln[i] = sk.SketchLines.AddByTwoPoints(ln[i - 1].EndSketchPoint, at(zr[i + 1][0], zr[i + 1][1]));
            ln[n - 1] = sk.SketchLines.AddByTwoPoints(ln[n - 2].EndSketchPoint, ln[0].StartSketchPoint);
            var dc = sk.DimensionConstraints; int k = 0;
            for (int i = 0; i < n; i++)
            {
                var sp = ln[i].StartSketchPoint; var tp = at(zr[i][0] * 1.2, zr[i][1] + 0.05 * ++k);
                dc.AddTwoPointDistance(org, sp, DimensionOrientationEnum.kHorizontalDim, tp, false);
                dc.AddTwoPointDistance(org, sp, DimensionOrientationEnum.kVerticalDim, tp, false);
            }
            sk.Visible = false;
            return sk;
        }

        static double[][] Zr(Run r)
        {
            var p = r.Prof; double z = r.Zc;
            return new[] { new[] { z - p.HwIn, p.RIn }, new[] { z + p.HwIn, p.RIn }, new[] { z + p.HwOut, p.ROut }, new[] { z - p.HwOut, p.ROut } };
        }

        void AffectOnly(Action<ObjectCollection> set, SurfaceBody b)
        {
            if (cd.SurfaceBodies.Count < 2) return;
            var c = app.TransientObjects.CreateObjectCollection(); c.Add(b); Try(() => set(c));
        }

        static void DeleteAll(List<object> made)
        { for (int i = made.Count - 1; i >= 0; i--) { dynamic d = made[i]; try { d.Delete(); } catch { } } }

        static void Name(object o, string n) { dynamic d = o; for (int i = 0; i < 200; i++) { try { d.Name = i == 0 ? n : n + " (" + (i + 1) + ")"; return; } catch { } } }

        /// <summary>Cuts one thread. Leaves the part unchanged if it fails.</summary>
        public Built Cut(Target t, ThreadSpec s, ThreadOptions o)
        {
            if (t.Conical && !s.Tapered) throw new ThreadException("The face is tapered but " + s.Designation + " is a straight thread.");
            if (!t.Conical && s.Tapered) throw new ThreadException(s.Designation + " is a tapered thread and needs a tapered hole. Create it with Inventor's Hole command (Taper Tapped).");
            if (Existing(t) != null) throw new ThreadException(s.Designation + ": already modelled here.");
            var made = new List<object>(); var body = t.Faces[0].SurfaceBody;
            try
            {
                if (!t.Internal && (o.Chamfer || o.Undercut)) t = Prepare(t, s, o, made);
                var run = Plan(t, s, o);
                body = t.Faces[0].SurfaceBody;
                var ax = cd.WorkAxes.AddByRevolvedFace(t.Faces[0], false); ax.Visible = false; made.Add(ax);
                bool assoc; double[] radial;
                var wp = StartPoint(t, ax, made, out assoc);
                var pl = AxialPlane(ax, wp, t, made);
                var sk = Draw(pl, ax, wp, t, Zr(run), made, out radial);
                bool rev = V.Dot(V.Of(ax.Line.Direction), t.A) < 0;
                var pr = sk.Profiles.AddForSolid();
                var coil = cd.Features.CoilFeatures.AddByPitchAndRevolution(pr, ax, s.Pitch, run.Revs, PartFeatureOperationEnum.kCutOperation, rev, !s.RightHanded, run.Taper);
                made.Add(coil);
                AffectOnly(c => coil.SetAffectedBodies(c), body);
                if (coil.HealthStatus != HealthStatusEnum.kUpToDateHealth) throw new ThreadException(s.Designation + ": Inventor could not compute the coil (" + coil.HealthStatus + ").");
                string label = "Thread " + s.Designation;
                Name(coil, label); Name(ax, label + " axis"); Name(pl, label + " plane"); Name(wp, label + " start"); Name(sk, label + " profile");
                Save(coil, t, s, o, run);
                return new Built { Coil = coil, Target = t, Spec = s, Start = run.Zc, Revolutions = run.Revs, Radial = radial, OpenStart = run.OpenStart, OpenEnd = run.OpenEnd, Associative = assoc };
            }
            catch (ThreadException) { DeleteAll(made); throw; }
            catch (Exception e) { DeleteAll(made); throw new ThreadException(s.Designation + ": Inventor rejected the thread geometry (" + e.Message.Trim() + ")."); }
        }

        // Lead-in chamfer and thread undercut on a shaft; returns the shortened cylinder.
        Target Prepare(Target t, ThreadSpec s, ThreadOptions o, List<object> made)
        {
            if (t.Conical) throw new ThreadException("Chamfer and undercut are only available on straight shafts.");
            double skip; Orient(t, s, o.Flip, out skip);
            double root = s.MinorR - o.Clearance, r = t.R0, L = o.Length > 0 && o.Length < t.Z1 ? o.Length : t.Z1;
            var mid = t.At(L / 4); double rad = t.R0;
            if (o.Undercut)
            {
                double w = o.UndercutWidth > 0 ? o.UndercutWidth : 3 * s.Pitch, rg = root - 0.1 * s.Pitch;
                if (w > 0.6 * L) throw new ThreadException("The undercut is too wide for this threaded length.");
                if (rg <= 0) throw new ThreadException("The undercut is too deep for this shaft.");
                var ax = cd.WorkAxes.AddByRevolvedFace(t.Faces[0], false); ax.Visible = false; made.Add(ax);
                bool a; double[] x; var wp = StartPoint(t, ax, made, out a); var pl = AxialPlane(ax, wp, t, made);
                var sk = Draw(pl, ax, wp, t, new[] { new[] { L - w, rg }, new[] { L, rg }, new[] { L, r * 1.05 }, new[] { L - w, r * 1.05 } }, made, out x);
                var body = t.Faces[0].SurfaceBody;
                var rv = cd.Features.RevolveFeatures.AddFull(sk.Profiles.AddForSolid(), ax, PartFeatureOperationEnum.kCutOperation); made.Add(rv);
                AffectOnly(c => rv.SetAffectedBodies(c), body);
                string lb = "Undercut " + s.Designation; Name(rv, lb); Name(ax, lb + " axis"); Name(pl, lb + " plane"); Name(wp, lb + " start"); Name(sk, lb + " profile");
                t = Refind(mid, t.A, rad, t);
            }
            if (o.Chamfer)
            {
                Edge edge = null; Orient(t, s, o.Flip, out skip);
                foreach (var f in t.Faces) foreach (Edge e in f.Edges)
                    {
                        if (e.GeometryType != CurveTypeEnum.kCircleCurve || V.Len(V.Sub(V.Of(((Circle)e.Geometry).Center), t.O)) > 1e-4) continue;
                        foreach (Face n in e.Faces) if (n.SurfaceType == SurfaceTypeEnum.kPlaneSurface) edge = e;
                    }
                if (edge != null)       // no flat end means it is already chamfered or rounded
                {
                    var ec = app.TransientObjects.CreateEdgeCollection(); ec.Add(edge);
                    var ch = cd.Features.ChamferFeatures.AddUsingDistance(ec, Math.Min(r - root, 0.8 * r), false, false, false); made.Add(ch);
                    Name(ch, "Lead-in " + s.Designation);
                    t = Refind(mid, t.A, rad, t);
                }
            }
            return t;
        }

        Target Refind(double[] mid, double[] axis, double radius, Target old)
        {
            var faces = new List<Face>();
            foreach (SurfaceBody b in cd.SurfaceBodies) foreach (Face f in b.Faces)
                    if (f.SurfaceType == SurfaceTypeEnum.kCylinderSurface) { var c = (Cylinder)f.Geometry; if (Math.Abs(c.Radius - radius) < Eps && V.Off(V.Of(c.BasePoint), mid, axis) < Eps && Math.Abs(V.Dot(V.Of(c.AxisVector), axis)) > 1 - 1e-8) faces.Add(f); }
            foreach (var g in Group(faces))
            { double z = V.Dot(V.Sub(mid, g.O), g.A); if (z >= g.Z0 - Eps && z <= g.Z1 + Eps) { if (g.Spec == null) g.Spec = old.Spec; return g; } }
            throw new ThreadException("Lost track of the shaft after adding the undercut or chamfer.");
        }

        // ---------------------------------------------------------------- bookkeeping and update

        static string F(double d) { return d.ToString("R", CultureInfo.InvariantCulture); }
        static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        void Save(CoilFeature c, Target t, ThreadSpec s, ThreadOptions o, Run r)
        {
            AttributeSet a = c.AttributeSets.get_NameIsUsed(AttrSet) ? c.AttributeSets[AttrSet] : c.AttributeSets.Add(AttrSet);
            Action<string, string> put = (k, v) => { if (a.get_NameIsUsed(k)) a[k].Value = v; else a.Add(k, ValueTypeEnum.kStringType, v); };
            // Start point as an offset along the axis, so it stays valid when the hole is moved sideways.
            put("Spec", string.Join("|", new[] { s.Type, s.Designation, s.Class, s.Internal ? "1" : "0", s.RightHanded ? "1" : "0", s.Tapered ? "1" : "0", F(s.Pitch), F(s.MajorR), F(s.PitchR), F(s.MinorR), F(s.Height), F(s.Angle) }));
            put("Options", string.Join("|", new[] { F(o.Clearance), F(o.Length), o.Flip ? "1" : "0", F(o.AngleOverride) }));
            put("Range", string.Join("|", new[] { F(t.O[0]), F(t.O[1]), F(t.O[2]), F(t.Z1), F(t.R0), r.OpenStart ? "1" : "0", t.Info != null ? "1" : "0" }));
        }

        static string[] Load(CoilFeature c, string k) { return Convert.ToString(c.AttributeSets[AttrSet][k].Value).Split('|'); }

        public List<CoilFeature> Modeled()
        {
            var r = new List<CoilFeature>();
            foreach (CoilFeature c in cd.Features.CoilFeatures) if (c.AttributeSets.get_NameIsUsed(AttrSet)) r.Add(c);
            return r;
        }

        CoilFeature Existing(Target t)
        {
            foreach (var c in Modeled())
            {
                if (c.Suppressed) continue;
                var ax = c.AxisEntity as WorkAxis; if (ax == null) continue;
                double[] d = V.Of(ax.Line.Direction), p = V.Of(ax.Line.RootPoint);
                if (Math.Abs(V.Dot(d, t.A)) < 1 - 1e-8 || V.Off(p, t.O, t.A) > Eps) continue;
                var rg = Load(c, "Range"); var sp = Load(c, "Spec"); if ((sp[3] == "1") != t.Internal) continue;
                if (Math.Abs(D(rg[4]) - t.RadiusAt(t.Z0)) > 0.5 * D(sp[6]) && Math.Abs(D(rg[4]) - t.RadiusAt(t.Z1)) > 0.5 * D(sp[6])) continue;
                double z = V.Dot(V.Sub(new[] { D(rg[0]), D(rg[1]), D(rg[2]) }, t.O), t.A);
                if (z > t.Z0 - 2 * D(sp[6]) && z < t.Z1 + 2 * D(sp[6])) return c;
            }
            return null;
        }

        /// <summary>Re-reads every hole and resizes its thread in place, so later features survive.</summary>
        public int UpdateAll(List<string> problems)
        {
            int n = 0;
            foreach (var c in Modeled())
            {
                string name = c.Name;
                try { if (!c.Suppressed) { UpdateOne(c); n++; } }
                catch (Exception e) { problems.Add(name + ": " + e.Message); }
            }
            cd.SetEndOfPartToTopOrBottom(false); doc.Update();
            foreach (var c in Modeled()) if (!c.Suppressed && c.HealthStatus != HealthStatusEnum.kUpToDateHealth) problems.Add(c.Name + ": not healthy after the update (" + c.HealthStatus + ").");
            return n;
        }

        void UpdateOne(CoilFeature c)
        {
            var sp = Load(c, "Spec"); var op = Load(c, "Options"); var rg = Load(c, "Range");
            var o = new ThreadOptions { Clearance = D(op[0]), Length = D(op[1]), Flip = op[2] == "1", AngleOverride = D(op[3]) };
            bool inside = sp[3] == "1", hadInfo = rg[6] == "1"; double oldR = D(rg[4]);
            var ax = (WorkAxis)c.AxisEntity; var sk = (PlanarSketch)c.Profile.Parent;
            Target t; Run run; ThreadSpec s;
            c.SetEndOfPart(true);           // roll back to just before the thread and look at the bare hole
            try
            {
                double[] d = V.Of(ax.Line.Direction), p = V.Of(ax.Line.RootPoint), was = { D(rg[0]), D(rg[1]), D(rg[2]) };
                var faces = new List<Face>();
                foreach (SurfaceBody b in cd.SurfaceBodies) foreach (Face f in b.Faces)
                    {
                        if (!IsRound(f)) continue;
                        double[] q, a; double r;
                        if (f.SurfaceType == SurfaceTypeEnum.kCylinderSurface) { var y = (Cylinder)f.Geometry; q = V.Of(y.BasePoint); a = V.Of(y.AxisVector); r = y.Radius; }
                        else { var y = (Cone)f.Geometry; q = V.Of(y.BasePoint); a = V.Of(y.AxisVector); r = y.Radius; }
                        if (V.Off(q, p, d) > Eps || Math.Abs(V.Dot(a, d)) < 1 - 1e-8) continue;
                        if ((InfoOf(f) != null) != hadInfo) continue;
                        if (!hadInfo && Math.Abs(r - oldR) > 0.1 * D(sp[6])) continue;
                        faces.Add(f);
                    }
                t = Group(faces).Where(g => g.Internal == inside)
                    .OrderBy(g => { double z = V.Dot(V.Sub(was, g.O), g.A); return Math.Max(0, Math.Max(g.Z0 - z, z - g.Z1)); }).FirstOrDefault();
                if (t == null) throw new ThreadException("its hole or shaft can no longer be found. Delete this thread and add it again.");
                s = t.Spec ?? new ThreadSpec { Type = sp[0], Designation = sp[1], Class = sp[2], Internal = inside, RightHanded = sp[4] == "1", Tapered = sp[5] == "1", Pitch = D(sp[6]), MajorR = D(sp[7]), PitchR = D(sp[8]), MinorR = D(sp[9]), Height = D(sp[10]), Angle = D(sp[11]) };
                run = Plan(t, s, o);
                if (run.OpenStart != (rg[5] == "1") || s.RightHanded != (sp[4] == "1"))
                    throw new ThreadException("the start of the thread or its hand has changed. Delete this thread and add it again.");
            }
            finally { cd.SetEndOfPartToTopOrBottom(false); }
            var zr = Zr(run); var dc = sk.DimensionConstraints;
            for (int i = 0; i < zr.Length; i++) for (int k = 0; k < 2; k++)
                {
                    var par = ((TwoPointDistanceDimConstraint)dc[2 * i + k + 1]).Parameter; double v = Math.Abs(zr[i][k]);
                    if (Math.Abs(par._Value - v) > 1e-7) par._Value = v;
                }
            c.SetPitchAndRevolutionExtent(s.Pitch, run.Revs, run.Taper);
            Save(c, t, s, o, run);
            if (s.Designation != sp[1]) Name(c, "Thread " + s.Designation);
        }
    }
}
