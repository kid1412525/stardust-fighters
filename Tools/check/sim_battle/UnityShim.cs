// Minimal stand-in for the UnityEngine types the logic layer uses, so battles can run headless on plain .NET.
// Math semantics follow UnityEngine (left-handed, Quaternion * Vector3, Euler order Z→X→Y, LookRotation, RotateTowards…).
// Throwaway test harness — not part of the Unity project.
using System;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 up => new Vector2(0f, 1f);
        public static Vector2 right => new Vector2(1f, 0f);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => (float)Math.Sqrt(x * x + y * y);
        public Vector2 normalized { get { float m = magnitude; return m > 1e-5f ? new Vector2(x / m, y / m) : zero; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 ClampMagnitude(Vector2 v, float m) { float l = v.magnitude; return l > m ? v * (m / l) : v; }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Mathf.Clamp01(t); return a + (b - a) * t; }
        public override string ToString() => "(" + x.ToString("F2") + ", " + y.ToString("F2") + ")";
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0f; }
        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);
        public float this[int i] { get => i == 0 ? x : i == 1 ? y : z; set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; } }
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(x * x + y * y + z * z);
        public Vector3 normalized => Normalize(this);
        public void Normalize() { this = Normalize(this); }
        public static Vector3 Normalize(Vector3 v) { float m = v.magnitude; return m > 1e-5f ? new Vector3(v.x / m, v.y / m, v.z / m) : zero; }
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { t = Mathf.Clamp01(t); return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        public static Vector3 Project(Vector3 v, Vector3 n) { float s = Dot(n, n); return s < 1e-15f ? zero : n * (Dot(v, n) / s); }
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) { float s = Dot(n, n); return s < 1e-15f ? v : v - n * (Dot(v, n) / s); }
        public static Vector3 Reflect(Vector3 d, Vector3 n) => d - n * (2f * Dot(n, d));
        public static Vector3 ClampMagnitude(Vector3 v, float max) { float m2 = v.sqrMagnitude; if (m2 > max * max) { float m = (float)Math.Sqrt(m2); return v / m * max; } return v; }
        public static Vector3 MoveTowards(Vector3 c, Vector3 t, float maxDelta)
        {
            Vector3 d = t - c; float m = d.magnitude;
            if (m <= maxDelta || m < 1e-9f) return t;
            return c + d / m * maxDelta;
        }
        public static float Angle(Vector3 a, Vector3 b)
        {
            float den = (float)Math.Sqrt(a.sqrMagnitude * b.sqrMagnitude);
            if (den < 1e-15f) return 0f;
            float d = Mathf.Clamp(Dot(a, b) / den, -1f, 1f);
            return (float)Math.Acos(d) * Mathf.Rad2Deg;
        }
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            float u = Angle(from, to);
            Vector3 c = Cross(from, to);
            float s = Mathf.Sign(axis.x * c.x + axis.y * c.y + axis.z * c.z);
            return u * s;
        }
        static Vector3 AnyPerp(Vector3 v)
        {
            Vector3 p = Math.Abs(v.x) < 0.9f ? Cross(v, right) : Cross(v, up);
            return Normalize(p);
        }
        static Vector3 Rodrigues(Vector3 v, Vector3 k, float ang)
        {
            float c = (float)Math.Cos(ang), s = (float)Math.Sin(ang);
            return v * c + Cross(k, v) * s + k * (Dot(k, v) * (1f - c));
        }
        public static Vector3 RotateTowards(Vector3 current, Vector3 target, float maxRadians, float maxMagnitudeDelta)
        {
            float cm = current.magnitude, tm = target.magnitude;
            if (cm > 1e-6f && tm > 1e-6f)
            {
                Vector3 cd = current / cm, td = target / tm;
                float dot = Mathf.Clamp(Dot(cd, td), -1f, 1f);
                float ang = (float)Math.Acos(dot);
                float nm = Mathf.MoveTowards(cm, tm, maxMagnitudeDelta);
                if (ang <= maxRadians) return td * nm;
                Vector3 axis = Cross(cd, td);
                if (axis.sqrMagnitude < 1e-12f) axis = AnyPerp(cd); else axis = Normalize(axis);
                return Rodrigues(cd, axis, maxRadians) * nm;
            }
            return MoveTowards(current, target, maxMagnitudeDelta);
        }
        public static Vector3 Slerp(Vector3 a, Vector3 b, float t)
        {
            t = Mathf.Clamp01(t);
            float am = a.magnitude, bm = b.magnitude;
            if (am < 1e-6f || bm < 1e-6f) return Lerp(a, b, t);
            Vector3 ad = a / am, bd = b / bm;
            float ang = (float)Math.Acos(Mathf.Clamp(Dot(ad, bd), -1f, 1f));
            Vector3 axis = Cross(ad, bd);
            if (axis.sqrMagnitude < 1e-12f) { if (Dot(ad, bd) > 0f) return Lerp(a, b, t); axis = AnyPerp(ad); } else axis = Normalize(axis);
            return Rodrigues(ad, axis, ang * t) * (am + (bm - am) * t);
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 a, Vector3 b) { Vector3 d = a - b; return d.sqrMagnitude < 9.99999944E-11f; }
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object o) => o is Vector3 v && v.x == x && v.y == y && v.z == z;
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);
        public override string ToString() => "(" + x.ToString("F1") + ", " + y.ToString("F1") + ", " + z.ToString("F1") + ")";
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
        public static Quaternion operator *(Quaternion l, Quaternion r) => new Quaternion(
            l.w * r.x + l.x * r.w + l.y * r.z - l.z * r.y,
            l.w * r.y + l.y * r.w + l.z * r.x - l.x * r.z,
            l.w * r.z + l.z * r.w + l.x * r.y - l.y * r.x,
            l.w * r.w - l.x * r.x - l.y * r.y - l.z * r.z);
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            float x = q.x * 2f, y = q.y * 2f, z = q.z * 2f;
            float xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
            return new Vector3(
                (1f - (yy + zz)) * v.x + (xy - wz) * v.y + (xz + wy) * v.z,
                (xy + wz) * v.x + (1f - (xx + zz)) * v.y + (yz - wx) * v.z,
                (xz - wy) * v.x + (yz + wx) * v.y + (1f - (xx + yy)) * v.z);
        }
        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        public static Quaternion Normalize(Quaternion q)
        {
            float m = (float)Math.Sqrt(Dot(q, q));
            return m < 1e-12f ? identity : new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }
        public Quaternion normalized => Normalize(this);
        public static Quaternion AngleAxis(float deg, Vector3 axis)
        {
            Vector3 a = axis.normalized;
            if (a.sqrMagnitude < 1e-12f) return identity;
            float h = deg * Mathf.Deg2Rad * 0.5f, s = (float)Math.Sin(h);
            return new Quaternion(a.x * s, a.y * s, a.z * s, (float)Math.Cos(h));
        }
        public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);
        public static Quaternion Euler(Vector3 e) => Euler(e.x, e.y, e.z);
        public static Quaternion Inverse(Quaternion q) { float n = Dot(q, q); if (n < 1e-12f) return identity; return new Quaternion(-q.x / n, -q.y / n, -q.z / n, q.w / n); }
        public static float Angle(Quaternion a, Quaternion b)
        {
            float d = Math.Min(Math.Abs(Dot(a, b)), 1f);
            return d > 1f - 1e-6f ? 0f : (float)Math.Acos(d) * 2f * Mathf.Rad2Deg;
        }
        public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            float cos = Dot(a, b);
            if (cos < 0f) { b = new Quaternion(-b.x, -b.y, -b.z, -b.w); cos = -cos; }
            float k0, k1;
            if (cos > 0.9995f) { k0 = 1f - t; k1 = t; }
            else
            {
                float ang = (float)Math.Acos(cos), s = (float)Math.Sin(ang);
                k0 = (float)Math.Sin((1f - t) * ang) / s; k1 = (float)Math.Sin(t * ang) / s;
            }
            return Normalize(new Quaternion(a.x * k0 + b.x * k1, a.y * k0 + b.y * k1, a.z * k0 + b.z * k1, a.w * k0 + b.w * k1));
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Quaternion Lerp(Quaternion a, Quaternion b, float t)
        {
            t = Mathf.Clamp01(t);
            if (Dot(a, b) < 0f) b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
            return Normalize(new Quaternion(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t));
        }
        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDeg)
        {
            float ang = Angle(from, to);
            if (ang == 0f) return to;
            return SlerpUnclamped(from, to, Math.Min(1f, maxDeg / ang));
        }
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            Vector3 f = forward.normalized;
            if (f.sqrMagnitude < 1e-12f) return identity;
            Vector3 r = Vector3.Cross(up, f);
            if (r.sqrMagnitude < 1e-12f) r = Vector3.Cross(Math.Abs(f.y) < 0.9f ? Vector3.up : Vector3.forward, f);
            r = r.normalized;
            Vector3 u = Vector3.Cross(f, r);
            float m00 = r.x, m01 = u.x, m02 = f.x, m10 = r.y, m11 = u.y, m12 = f.y, m20 = r.z, m21 = u.z, m22 = f.z;
            float tr = m00 + m11 + m22;
            Quaternion q;
            if (tr > 0f) { float s = (float)Math.Sqrt(tr + 1f) * 2f; q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s); }
            else if (m00 > m11 && m00 > m22) { float s = (float)Math.Sqrt(1f + m00 - m11 - m22) * 2f; q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s); }
            else if (m11 > m22) { float s = (float)Math.Sqrt(1f + m11 - m00 - m22) * 2f; q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s); }
            else { float s = (float)Math.Sqrt(1f + m22 - m00 - m11) * 2f; q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s); }
            return Normalize(q);
        }
        public static Quaternion FromToRotation(Vector3 from, Vector3 to)
        {
            Vector3 a = from.normalized, b = to.normalized;
            float d = Vector3.Dot(a, b);
            if (d > 0.999999f) return identity;
            if (d < -0.999999f) { Vector3 ax = Vector3.Cross(Vector3.right, a); if (ax.sqrMagnitude < 1e-6f) ax = Vector3.Cross(Vector3.up, a); return AngleAxis(180f, ax); }
            Vector3 c = Vector3.Cross(a, b);
            return Normalize(new Quaternion(c.x, c.y, c.z, 1f + d));
        }
        public Vector3 eulerAngles
        {
            get
            {
                Vector3 f = this * Vector3.forward, u = this * Vector3.up;
                float pitch = -(float)Math.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
                float yaw = (float)Math.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                Quaternion noRoll = Euler(pitch, yaw, 0f);
                Vector3 u0 = noRoll * Vector3.up;
                float roll = Vector3.SignedAngle(u0, u, f);
                return new Vector3(Mathf.Repeat(pitch, 360f), Mathf.Repeat(yaw, 360f), Mathf.Repeat(roll, 360f));
            }
        }
        public override string ToString() => "(" + x.ToString("F3") + ", " + y.ToString("F3") + ", " + z.ToString("F3") + ", " + w.ToString("F3") + ")";
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color red => new Color(1f, 0f, 0f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public static Color Lerp(Color x, Color y, float t) { t = Mathf.Clamp01(t); return new Color(x.r + (y.r - x.r) * t, x.g + (y.g - x.g) * t, x.b + (y.b - x.b) * t, x.a + (y.a - x.a) * t); }
        public static Color operator *(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, c.a * f);
    }

    public class Transform { public Vector3 position; public Quaternion rotation = Quaternion.identity; public Vector3 forward => rotation * Vector3.forward; public Vector3 up => rotation * Vector3.up; public Vector3 right => rotation * Vector3.right; }
    public class Camera { public Transform transform = new Transform(); }

    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;
        public const float Infinity = float.PositiveInfinity, NegativeInfinity = float.NegativeInfinity;
        public static readonly float Epsilon = float.Epsilon;
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Acos(float f) => (float)Math.Acos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int f) => Math.Abs(f);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Exp(float f) => (float)Math.Exp(f);
        public static float Log(float f) => (float)Math.Log(f);
        public static float Log10(float f) => (float)Math.Log10(f);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(params float[] v) { float m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] < m) m = v[i]; return m; }
        public static float Max(params float[] v) { float m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] > m) m = v[i]; return m; }
        public static int Min(params int[] v) { int m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] < m) m = v[i]; return m; }
        public static int Max(params int[] v) { int m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] > m) m = v[i]; return m; }
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static int Clamp(int v, int a, int b) => v < a ? a : (v > b ? b : v);
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0f;
        public static float SmoothStep(float a, float b, float t) { t = Clamp01(t); t = -2f * t * t * t + 3f * t * t; return b * t + a * (1f - t); }
        public static bool Approximately(float a, float b) => Math.Abs(b - a) < Math.Max(1E-06f * Math.Max(Math.Abs(a), Math.Abs(b)), 1.1754944E-38f * 8f);
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);
        public static float PingPong(float t, float length) { t = Repeat(t, length * 2f); return length - Math.Abs(t - length); }
        public static float DeltaAngle(float current, float target) { float d = Repeat(target - current, 360f); if (d > 180f) d -= 360f; return d; }
        public static float LerpAngle(float a, float b, float t) { float d = Repeat(b - a, 360f); if (d > 180f) d -= 360f; return a + d * Clamp01(t); }
        public static float MoveTowards(float c, float t, float maxDelta) => Math.Abs(t - c) <= maxDelta ? t : c + Sign(t - c) * maxDelta;
        public static float MoveTowardsAngle(float c, float t, float maxDelta) { float d = DeltaAngle(c, t); if (-maxDelta < d && d < maxDelta) return t; t = c + d; return MoveTowards(c, t, maxDelta); }
    }

    public enum LogType { Error, Assert, Warning, Log, Exception }

    public static class Debug
    {
        public static bool Verbose;
        public static int Warnings, Errors;
        public static void Log(object o)
        {
            string s = o?.ToString() ?? "null";
            if (Verbose || s.StartsWith("[AutoTest]")) Console.WriteLine(s);
            Application.Raise(s, LogType.Log);
        }
        public static void LogWarning(object o) { Warnings++; Console.WriteLine("WARN " + o); Application.Raise(o?.ToString(), LogType.Warning); }
        public static void LogError(object o) { Errors++; Console.WriteLine("ERROR " + o); Application.Raise(o?.ToString(), LogType.Error); }
        public static void LogException(Exception e) { Errors++; Console.WriteLine("EXCEPTION " + e); Application.Raise(e.Message, LogType.Exception); }
    }

    public static class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceived;
        public static string persistentDataPath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "stardust_sim");
        public static bool QuitCalled; public static bool isFocused => true;
        public static void Quit() { QuitCalled = true; }
        internal static void Raise(string c, LogType t) { logMessageReceived?.Invoke(c, "", t); }
    }

    public static class Time { public static int captureFramerate; public static float deltaTime = 1f / 30f, unscaledTime, time; }

    public struct FrameTiming { public double cpuFrameTime, cpuMainThreadFrameTime, cpuMainThreadPresentWaitTime, cpuRenderThreadFrameTime, gpuFrameTime; }
    public static class FrameTimingManager { public static void CaptureFrameTimings() { } public static uint GetLatestTimings(uint n, FrameTiming[] into) => 0; }

    public static class ScreenCapture { public static int Shots; public static void CaptureScreenshot(string path) { Shots++; } }

    public static class JsonUtility
    {
        public static string ToJson(object o) => "{}";
        public static string ToJson(object o, bool pretty) => "{}";
        public static T FromJson<T>(string s) => Activator.CreateInstance<T>();
    }
}

namespace UnityEngine.InputSystem
{
    namespace Controls
    {
        public class DpadControl { public ButtonControl up, down, left, right; }
        public class ButtonControl { public bool isPressed => false; public bool wasPressedThisFrame => false; public bool wasReleasedThisFrame => false; public float ReadValue() => 0f; }
        public class KeyControl : ButtonControl { }
        public class Vector2Control { public Vector2 ReadValue() => default; }
        public class StickControl : Vector2Control { }
    }
    public enum Key { None, Space, Enter, Escape, LeftShift, RightShift, Tab, A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z, Digit1, Digit2, Digit3, Digit4 }
    public class Keyboard
    {
        public static Keyboard current => null;
        public Controls.KeyControl this[Key k] => null;
        public Controls.KeyControl wKey, aKey, sKey, dKey, qKey, eKey, rKey, fKey, spaceKey, leftShiftKey, rightShiftKey, escapeKey, enterKey, tabKey, upArrowKey, downArrowKey, leftArrowKey, rightArrowKey, pKey;
    }
    public class Mouse
    {
        public static Mouse current => null;
        public Controls.Vector2Control position, delta, scroll;
        public Controls.ButtonControl leftButton, rightButton, middleButton;
    }
    public class Gamepad
    {
        public static Gamepad current => null;
        public Controls.StickControl leftStick, rightStick;
        public Controls.DpadControl dpad;
        public Controls.ButtonControl buttonSouth, buttonEast, buttonWest, buttonNorth, leftShoulder, rightShoulder, leftTrigger, rightTrigger, startButton, selectButton, leftStickButton, rightStickButton;
    }
}
