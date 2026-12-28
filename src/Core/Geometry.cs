// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>
/// Trigonometry built only from + - * / and square root. Those give the same
/// answer on every machine; the system's own Sin and Atan2 may not, and a replay
/// must match exactly.
/// </summary>
public static class Exact
{
    public const double Pi = 3.14159265358979323846;

    public static double Radians(double degrees) => degrees * (Pi / 180);
    public static double Degrees(double radians) => radians * (180 / Pi);

    public static double Sin(double x)
    {
        x -= 2 * Pi * Math.Floor(x / (2 * Pi) + 0.5); // to -Pi..Pi
        double term = x, sum = x;
        for (var n = 1; n <= 12; n++)
        {
            term *= -x * x / (2 * n * (2 * n + 1));
            sum += term;
        }
        return sum;
    }

    public static double Cos(double x) => Sin(x + Pi / 2);

    public static double Atan2(double y, double x)
    {
        if (x == 0 && y == 0) return 0;
        var steep = Math.Abs(y) > Math.Abs(x);
        var angle = Atan(steep ? Math.Abs(x) / Math.Abs(y) : Math.Abs(y) / Math.Abs(x));
        if (steep) angle = Pi / 2 - angle;
        if (x < 0) angle = Pi - angle;
        return y < 0 ? -angle : angle;
    }

    private static double Atan(double z) // for 0..1
    {
        if (z > 0.4142) return Pi / 4 + Series((z - 1) / (z + 1));
        return Series(z);

        static double Series(double z)
        {
            double power = z, sum = z;
            for (var n = 1; n <= 16; n++)
            {
                power *= -z * z;
                sum += power / (2 * n + 1);
            }
            return sum;
        }
    }
}

/// <summary>A point or direction. x is to starboard, y is up and -z is ahead,
/// as in GLB models. Written as [x, y, z] in files.</summary>
[JsonConverter(typeof(Vec3Json))]
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0), Up = new(0, 1, 0), Ahead = new(0, 0, -1), Starboard = new(1, 0, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    [JsonIgnore] public double Length => Math.Sqrt(Dot(this));
    [JsonIgnore] public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

    public double DistanceTo(Vec3 b) => (b - this).Length;

    /// <summary>The same direction with length 1, or the fallback if there is none.</summary>
    public Vec3 Direction(Vec3 fallback = default)
    {
        var length = Length;
        return length < 1e-9 ? fallback : this * (1 / length);
    }

    /// <summary>This vector, shortened if needed to a greatest length.</summary>
    public Vec3 AtMost(double limit)
    {
        var length = Length;
        return length <= limit ? this : this * (limit / length);
    }

    private sealed class Vec3Json : JsonConverter<Vec3>
    {
        public override Vec3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var v = JsonSerializer.Deserialize<double[]>(ref reader, options);
            return v is { Length: 3 } ? new(v[0], v[1], v[2]) : throw new JsonException("expected three numbers, [x, y, z]");
        }

        public override void Write(Utf8JsonWriter writer, Vec3 v, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(v.X);
            writer.WriteNumberValue(v.Y);
            writer.WriteNumberValue(v.Z);
            writer.WriteEndArray();
        }
    }
}

/// <summary>Which way something is turned (a unit quaternion).</summary>
public readonly record struct Rotation(double W, double X, double Y, double Z)
{
    public static readonly Rotation None = new(1, 0, 0, 0);

    /// <summary>From the ship's own directions to the world's.</summary>
    public Vec3 ToWorld(Vec3 v)
    {
        var q = new Vec3(X, Y, Z);
        var t = q.Cross(v) * 2;
        return v + t * W + q.Cross(t);
    }

    public Vec3 ToLocal(Vec3 v) => new Rotation(W, -X, -Y, -Z).ToWorld(v);

    /// <summary>Turned by a rate (radians a second about the ship's own axes)
    /// for a short time.</summary>
    public Rotation Turned(Vec3 rate, double seconds)
    {
        var h = rate * (seconds / 2);
        double w = W - X * h.X - Y * h.Y - Z * h.Z,
            x = X + W * h.X + Y * h.Z - Z * h.Y,
            y = Y + W * h.Y + Z * h.X - X * h.Z,
            z = Z + W * h.Z + X * h.Y - Y * h.X;
        var k = 1 / Math.Sqrt(w * w + x * x + y * y + z * z);
        return new(w * k, x * k, y * k, z * k);
    }

    /// <summary>Level, with the bow toward a direction.</summary>
    public static Rotation Facing(Vec3 direction)
    {
        var d = direction.Direction(Vec3.Ahead);
        var yaw = Exact.Atan2(-d.X, -d.Z) / 2;
        var pitch = Exact.Atan2(d.Y, Math.Sqrt(d.X * d.X + d.Z * d.Z)) / 2;
        double cy = Exact.Cos(yaw), sy = Exact.Sin(yaw), cp = Exact.Cos(pitch), sp = Exact.Sin(pitch);
        return new(cy * cp, cy * sp, sy * cp, -sy * sp);
    }
}
