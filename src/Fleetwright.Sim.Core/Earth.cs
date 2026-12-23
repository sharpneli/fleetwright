namespace Fleetwright.Sim.Core;

/// <summary>The planet as a sphere: the one truth for the sim, everywhere (docs/battle/plan.md, "The world").
/// Positions are Earth-centred and Earth-fixed: x through 0°N 0°E, y through 0°N 90°E, z through the north pole.
/// Latitudes from map data are used as spherical ones. Angles in the API are degrees; nothing in the sim's state is
/// a latitude, longitude or heading, those are derived for the UI and orders.</summary>
public static class Earth
{
    /// <summary>The mean radius, metres. Sea level is this sphere.</summary>
    public const double Radius = 6_371_000;

    const double Deg = Math.PI / 180;

    /// <summary>The unit vector up (away from the centre) at a latitude and longitude.</summary>
    public static Vec3d Up(double latDeg, double lonDeg)
    {
        double lat = latDeg * Deg, lon = lonDeg * Deg, c = Maths.Cos(lat);
        return new Vec3d(c * Maths.Cos(lon), c * Maths.Sin(lon), Maths.Sin(lat));
    }

    /// <summary>The point at a latitude and longitude, at a height over sea level.</summary>
    public static Vec3d Position(double latDeg, double lonDeg, double height = 0) => Up(latDeg, lonDeg) * (Radius + height);

    /// <summary>Latitude in [-90, 90] and longitude in (-180, 180] of a point (or a direction); 0 longitude at the
    /// poles.</summary>
    public static (double Lat, double Lon) LatLon(Vec3d p)
    {
        double h = Math.Sqrt(p.X * p.X + p.Y * p.Y);
        double lat = Maths.Atan2(p.Z, h) / Deg;
        double lon = h > 0 ? Maths.Atan2(p.Y, p.X) / Deg : 0;
        return (lat, lon == -180 ? 180 : lon);
    }

    /// <summary>The angle between two directions from the centre, radians. atan2 of the cross and dot products, not
    /// acos of the dot: acos loses precision at small angles, and combat ranges are small angles.</summary>
    public static double Angle(Vec3d a, Vec3d b) => Maths.Atan2(Vec3d.Cross(a, b).Length, Vec3d.Dot(a, b));

    /// <summary>How much air a light from an elevation (its sine) comes through, in units of the air overhead: Kasten and
    /// Young (1989), 1 overhead (the fit's 0.9997 rounded up), 38 at the horizon; the sun's and the moon's extinction.</summary>
    public static double AirMass(double sinElevation)
    {
        double s = Math.Clamp(sinElevation, 0, 1), h = Maths.Asin(s) / Deg;
        return Math.Max(1 / (s + 0.50572 * Maths.Pow(h + 6.07995, -1.6364)), 1);
    }

    /// <summary>The great-circle distance at sea level between the points under a and b, metres.</summary>
    public static double Distance(Vec3d a, Vec3d b) => Radius * Angle(a, b);

    /// <summary>The unit vector east at a point. At the exact poles, where east has no meaning, the east of the 0°
    /// meridian's end (+y), so the frame is still a frame.</summary>
    public static Vec3d East(Vec3d p)
    {
        var e = new Vec3d(-p.Y, p.X, 0);   // z × p
        double l = e.Length;
        return l > 1e-9 * p.Length ? e / l : Vec3d.UnitY;
    }

    /// <summary>The unit vector north at a point (up × east).</summary>
    public static Vec3d North(Vec3d p) => Vec3d.Cross(p.Normalized(), East(p));

    /// <summary>The tangent unit vector at a point toward a heading, degrees clockwise from north.</summary>
    public static Vec3d Forward(Vec3d p, double headingDeg)
    {
        double h = headingDeg * Deg;
        return North(p) * Maths.Cos(h) + East(p) * Maths.Sin(h);
    }

    /// <summary>The heading of a tangent vector at a point, degrees clockwise from north, in [0, 360).</summary>
    public static double Heading(Vec3d p, Vec3d forward)
    {
        double h = Maths.Atan2(Vec3d.Dot(forward, East(p)), Vec3d.Dot(forward, North(p))) / Deg;
        return h < 0 ? h + 360 : h;
    }

    /// <summary>Moves a point a distance along the great circle its forward vector starts, keeping its height over
    /// the centre, and turns forward with it. Both rotate about their common axis (the circle's), so nothing breaks
    /// at the poles or the date line. Forward is kept a unit tangent, so repeated steps don't drift.</summary>
    public static void Advance(ref Vec3d position, ref Vec3d forward, double distance)
    {
        double r = position.Length;
        var up = position / r;
        double t = distance / r, c = Maths.Cos(t), s = Maths.Sin(t);
        var up2 = (up * c + forward * s).Normalized();
        var f2 = forward * c - up * s;
        position = up2 * r;
        forward = (f2 - up2 * Vec3d.Dot(f2, up2)).Normalized();
    }

    /// <summary>Turns a forward vector about the up at its point by an angle, radians, positive to starboard
    /// (clockwise seen from above: the heading grows). Starboard is forward × up, as in <see cref="ShipFrame"/>.</summary>
    public static Vec3d Turn(Vec3d position, Vec3d forward, double angle)
    {
        var up = position.Normalized();
        var starboard = Vec3d.Cross(forward, up);
        return (forward * Maths.Cos(angle) + starboard * Maths.Sin(angle)).Normalized();
    }

    /// <summary>Moves a point along the arc a ship makes holding a speed and a rate of turn: half the turn, the
    /// distance along the great circle, the other half. Second order in the step, so a track barely depends on how
    /// it's cut (docs/battle/plan.md step 2.2); with no turn it's <see cref="Advance"/> exactly.</summary>
    public static void Arc(ref Vec3d position, ref Vec3d forward, double distance, double turn)
    {
        if (turn != 0)
            forward = Turn(position, forward, turn / 2);
        Advance(ref position, ref forward, distance);
        if (turn != 0)
            forward = Turn(position, forward, turn / 2);
    }

    /// <summary>Moves a point a distance along a circle of constant curvature (rad/m, positive to starboard) from its
    /// forward vector, and turns forward with it: a coarse ship's turn (docs/battle/plan.md step 2.8), exact for any
    /// length of it, where <see cref="Arc"/> is a step's chord. Laid in the tangent plane and carried onto the sphere
    /// along the chord's great circle: out by (radius / Earth's radius)², nothing at a ship's turning circle. Zero
    /// curvature is <see cref="Advance"/> exactly.</summary>
    public static void Circle(ref Vec3d position, ref Vec3d forward, double distance, double curvature)
    {
        double turn = distance * curvature;
        if (turn == 0)
        {
            Advance(ref position, ref forward, distance);
            return;
        }
        double x = Maths.Sin(turn) / curvature, y = (1 - Maths.Cos(turn)) / curvature;   // ahead, to starboard
        double chord = Math.Sqrt(x * x + y * y), bearing = Maths.Atan2(y, x);
        var d = Turn(position, forward, bearing);
        Advance(ref position, ref d, chord);
        forward = Turn(position, d, turn - bearing);
    }

    /// <summary>The heading from one point toward another along the great circle, degrees clockwise from north, in
    /// [0, 360): the course a ship steers for it now.</summary>
    public static double Bearing(Vec3d from, Vec3d to)
    {
        var up = from.Normalized();
        var d = to - from;
        return Heading(from, d - up * Vec3d.Dot(d, up));
    }

    /// <summary>Whether a point is nearer a pole than a latitude, degrees (<see cref="SimSettings.PolarCapDeg"/>): where a
    /// compass course can't be held, so the helm and the rails steer straight on.</summary>
    public static bool InPolarCap(Vec3d p, double capLatDeg) => Math.Abs(p.Z) > p.Length * Maths.Sin(capLatDeg * Math.PI / 180);

    /// <summary>The point and forward vector a distance along a rhumb line (a constant compass course, which is what a
    /// helmsman holding a course steers) from a start: closed form through the Mercator latitude. Not for starts
    /// within a degree of a pole, where rhumb lines spiral in.</summary>
    public static void Rhumb(Vec3d start, double courseDeg, double distance, out Vec3d position, out Vec3d forward)
    {
        var (lat0d, lon0d) = LatLon(start);
        double lat0 = lat0d * Deg, th = courseDeg * Deg, t = distance / Radius;
        double lat = lat0 + t * Maths.Cos(th);
        double dlat = lat - lat0;
        double dpsi = Maths.Log(Maths.Tan(Math.PI / 4 + lat / 2) / Maths.Tan(Math.PI / 4 + lat0 / 2));
        double q = Math.Abs(dpsi) > 1e-12 ? dlat / dpsi : Maths.Cos(lat0);
        double lon = lon0d * Deg + t * Maths.Sin(th) / q;
        double c = Maths.Cos(lat);
        var up = new Vec3d(c * Maths.Cos(lon), c * Maths.Sin(lon), Maths.Sin(lat));
        position = up * start.Length;
        forward = Forward(position, courseDeg);
    }

    /// <summary>A latitude and longitude packed into a long as two int32 microdegrees (0.11 m), for commands, which
    /// are plain fixed-size data.</summary>
    public static long PackLatLon(double latDeg, double lonDeg) =>
        ((long)(int)Math.Round(latDeg * 1e6) << 32) | (uint)(int)Math.Round(lonDeg * 1e6);

    public static (double Lat, double Lon) UnpackLatLon(long packed) => ((int)(packed >> 32) / 1e6, (int)packed / 1e6);
}
