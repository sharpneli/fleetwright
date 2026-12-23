using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Combat;

/// <summary>Moves ships (docs/battle/plan.md step 2.2): the helmsman turns orders into a rudder angle, the rudder moves
/// at its gear's rate, the ship's rate of turn follows Nomoto's first-order model, its speed follows the forces of its
/// own power curve, and it moves along the arc its speed and rate of turn make. Near land the helmsman slides along the
/// coast and the step refuses it (<see cref="Slide"/>). Every ship, every tick: nothing here allocates, and a ship's
/// step reads only its own slot (and the immutable <see cref="Shore"/>), so ships can later be stepped in
/// parallel.</summary>
public static class ShipMotion
{
    const double Deg = Math.PI / 180;

    /// <summary>Moves every live ship off rails (on the fine tick) to <paramref name="nowMs"/> from wherever its pose
    /// is, keeping them off the land if there is any: a job over the slots (docs/battle/workers.md W2), each ship's
    /// step writing only her own slot, so in any order; by slot, a chunk's writes are its own stretch of the store's
    /// columns, not lines shared with another worker's. The time every participant spent on it, summed
    /// (<see cref="Workers.For{T}"/>).</summary>
    public static long StepAll(ShipStore s, long nowMs, SimSettings set, Shore? shore = null, Workers? workers = null) =>
        (workers ?? Workers.Inline).For(new StepJob(s, nowMs, set, shore), s.Slots, StepChunk, s.FineCount < StepMinShips ? int.MaxValue : 0);

    // a chunk's slots: 32 at ~160 ns a ship is a few µs, enough to pay a chunk's claim; under 64 ships (~10 µs a tick)
    // the dispatch costs about what it saves, so a small fight runs inline
    const int StepChunk = 32, StepMinShips = 64;

    readonly struct StepJob(ShipStore s, long nowMs, SimSettings set, Shore? shore) : IJob
    {
        public void Run(int from, int to, int worker)
        {
            for (int i = from; i < to; i++)
                if (s.IsFine(i) && s.poseMs[i] < nowMs)
                {
                    Step(s, i, (nowMs - s.poseMs[i]) / 1000.0, set, shore);
                    s.poseMs[i] = nowMs;
                }
        }
    }

    /// <summary>One ship, dt seconds.</summary>
    public static void Step(ShipStore s, int i, double dt, SimSettings set, Shore? shore = null)
    {
        var h = s.handling[i];
        double u0 = s.speed[i], r0 = s.yawRate[i];

        // the helm, then the rudder at its gear's rate
        double order = HelmOrder(s, i, h, set, shore);
        double d = s.rudder[i], step = h.RudderRateRadS * dt;
        s.rudder[i] = s.steering[i] switch
        {
            Steering.Free => d + Math.Clamp(order - d, -step, step),
            // by hand or steam aft, slower (docs/battle/damage-control.md DC7)
            Steering.Hand => d + Math.Clamp(order - d, -step * set.HandRudderShare, step * set.HandRudderShare),
            // by her engines: a share of hard over about the jam
            Steering.Engines => d + Math.Clamp(Math.Clamp(order, s.jamRudder[i] - set.EnginesRudderShare * h.HardOverRad,
                s.jamRudder[i] + set.EnginesRudderShare * h.HardOverRad) - d, -step, step),
            _ => s.jamRudder[i],   // jammed, or trailing
        };

        // the engines toward what's rung: power grows at the plant's rate, falls toward none at the throttle's. A stop
        // (0 kn rung) takes the way off, astern (or ahead, going astern) as hard as the plant may, and she then lies
        // still: resistance as v² alone never quite stops a ship (docs/battle/bugs.md "The slide"), and a convoy at its
        // beach or a ship home must stay put. No anchor, no depth: the game's, not the sea's.
        double p = s.power[i], want = s.powerOrder[i];
        bool stopping = s.speedOrderKn[i] == 0 && u0 != 0;
        if (stopping)
            want = s.StopPower(i, u0);
        if (p != 0 && (Math.Sign(want) != Math.Sign(p) || Math.Abs(want) < Math.Abs(p)))
        {
            double cut = h.PowerCutWs * dt, to = Math.Sign(want) == Math.Sign(p) ? want : 0;
            p = p > to ? Math.Max(p - cut, to) : Math.Min(p + cut, to);
        }
        else
            p += Math.Clamp(want - p, -h.PowerRateWs * dt, h.PowerRateWs * dt);
        s.power[i] = p;

        // the rate of turn: T·dr/dt + r = K·δ, exactly over the step for the rudder now
        double target = h.SteadyRate(s.rudder[i], u0);
        double r1 = target + (r0 - target) * Maths.Exp(-dt / h.T(u0, set));

        // speed: thrust from the power, resistance from the curve (more of it in a turn), implicit in the resistance
        // so a light fast boat is stable at any step
        double au = Math.Max(Math.Abs(u0), 0.01);
        double thrust = Math.Sign(p) * Math.Min(set.PropulsiveEfficiency * Math.Abs(p) / au, set.BollardThrustPerWatt * Math.Abs(p));
        double rs = au / h.SteadyRadiusM;   // the hard-over rate at this speed
        double q = Math.Min(r1 * r1 / (rs * rs), 1);
        double drag = set.PropulsiveEfficiency * h.PowerAtW(u0) * (1 + h.TurnDragFactor * q) / au;   // R(U), U ∝ R²
        double u1 = u0 + dt * (thrust - Math.Sign(u0) * drag) / (h.MassKg + dt * 2 * drag / au);
        if ((thrust == 0 || stopping) && Math.Sign(u1) != Math.Sign(u0))
        {
            u1 = 0;   // resistance stops a ship, never backs it; nor does a stop, which rings off as she comes to rest
            if (stopping)
                s.power[i] = 0;
        }
        s.speed[i] = u1;
        s.yawRate[i] = r1;

        // along the arc of the step's mean speed and rate of turn
        var pos = s.position[i];
        var fwd = s.forward[i];
        Earth.Arc(ref pos, ref fwd, 0.5 * (u0 + u1) * dt, 0.5 * (r0 + r1) * dt);
        s.position[i] = pos;
        s.forward[i] = fwd;
        if (shore != null)
            Slide.Backstop(s, i, h, shore, set);
    }

    /// <summary>Where the pose will be <paramref name="dt"/> seconds on if speed and rate of turn hold: what a renderer
    /// draws between snapshots, on the exact circle they make (a coarse ship's turn may be carried on a long way at
    /// speed, where a step's chord would cut inside it); with no speed, the turn on the spot.</summary>
    public static void Extrapolate(ref Vec3d position, ref Vec3d forward, double speed, double yawRate, double dt)
    {
        if (Math.Abs(speed) > 1e-9)
            Earth.Circle(ref position, ref forward, speed * dt, yawRate / speed);
        else
            forward = Earth.Turn(position, forward, yawRate * dt);
    }

    // ------------------------------------------------------------------ the helmsman

    /// <summary>The rudder the helmsman wants now, radians.</summary>
    static double HelmOrder(ShipStore s, int i, Handling h, SimSettings set, Shore? shore)
    {
        switch (s.helm[i])
        {
            case Helm.Rudder:
                return s.rudderOrder[i];
            case Helm.Course:
                if (Earth.InPolarCap(s.position[i], set.PolarCapDeg))
                    s.courseDeg[i] = Earth.Heading(s.position[i], s.forward[i]);   // near a pole: steer straight on
                double course = Slide.Course(s, i, h, s.courseDeg[i], shore, set, out bool hard);
                return Steer(s, i, h, course, set, hard);
            case Helm.Route:
                double leg = Slide.Course(s, i, h, RouteCourse(s, i, h, set), shore, set, out bool hardOnLeg);
                return Steer(s, i, h, leg, set, hardOnLeg);
            default:
                return s.rudder[i];
        }
    }

    /// <summary>Steers for a course: rudder proportional to the heading error he expects a little ahead (the swing
    /// carried on for his lead time: the ship's answer to the helm, and the time to bring the rudder back), so he meets
    /// the swing before it overshoots; within the order's rudder, or hard over when the land asks for it.</summary>
    static double Steer(ShipStore s, int i, Handling h, double courseDeg, SimSettings set, bool hardOver = false)
    {
        double heading = Earth.Heading(s.position[i], s.forward[i]);
        double e = courseDeg - heading;
        e -= 360 * Math.Round(e / 360);   // (-180, 180]: the shortest way round
        double lead = set.HelmLeadOverT * h.T(s.speed[i], set) + Math.Abs(s.rudder[i]) / h.RudderRateRadS;   // and the rudder's way back
        double ahead = e * Deg - s.yawRate[i] * lead;
        if (hardOver && Math.Abs(e) > set.SlideHardOverErrDeg)
            ahead = Math.Sign(e) * double.MaxValue;   // the land closing in: hard over, not easing it as the swing builds
        double limit = hardOver ? h.HardOverRad : s.courseRudder[i];
        return Math.Clamp(set.HelmGain * ahead, -limit, limit) * Math.Sign(s.speed[i] >= 0 ? 1 : -1);
    }

    /// <summary>The course for the route's next waypoint, moving on to the one after at the wheel-over point (the
    /// turn's radius times the tangent of half the change of course, before it). Past the last, the helm holds the
    /// course it arrived on.</summary>
    static double RouteCourse(ShipStore s, int i, Handling h, SimSettings set)
    {
        int cap = s.RouteCapacity, n = s.routeCount[i];
        bool loop = s.routeLoop[i] && n > 1;
        var pos = s.position[i];
        for (int tries = 0; ; tries++)
        {
            int k = s.routeNext[i];
            var wp = s.route[i * cap + k];
            double course = Earth.Bearing(pos, wp);
            double dist = Earth.Distance(pos, wp);
            if (k + 1 < n || loop)
            {
                if (tries > n)
                    return course;   // a loop smaller than the turn: steer for the next and let it come round
                var next = s.route[i * cap + (k + 1) % n];
                double arrive = Earth.Bearing(wp, next) - Earth.Bearing(wp, wp + (wp - pos));   // the change of course at wp
                arrive = Math.Abs(arrive - 360 * Math.Round(arrive / 360)) * Deg;
                // the arc tangent to both legs starts R tan(change / 2) before the waypoint; past 90° that runs off to
                // miles (11 R for a reversal), where the ship's advance in the turn is only about R: so no more than R
                double wheelOver = h.RadiusFor(s.courseRudder[i]) * Maths.Tan(Math.Min(arrive, 90 * Deg) / 2);
                if (dist <= Math.Max(wheelOver, set.ArrivalRadiusM))
                {
                    s.routeNext[i] = (k + 1) % n;
                    continue;
                }
                return course;
            }
            // the last: reached inside the arrival radius, or once it's abeam or astern close by
            bool passed = Vec3d.Dot(s.forward[i], wp - pos) <= 0 && dist < 2 * h.RadiusFor(s.courseRudder[i]);
            if (dist <= set.ArrivalRadiusM || passed)
            {
                double hold = Earth.Heading(pos, s.forward[i]);
                s.routeCount[i] = s.routeNext[i] = 0;
                s.helm[i] = Helm.Course;
                s.courseDeg[i] = hold;
                return hold;
            }
            return course;
        }
    }
}
