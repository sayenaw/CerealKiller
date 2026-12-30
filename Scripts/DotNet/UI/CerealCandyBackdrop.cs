using Godot;
using System;

namespace Gameplay.UI
{
    /// <summary>
    /// Playful, softly drifting cereal loops, glossy M&M candies, rainbow sugar sprinkles,
    /// and mini pastel marshmallow stars rendered behind StartMenu and MultiplayerLobby.
    /// </summary>
    public partial class CerealCandyBackdrop : Control
    {
        private enum ToppingKind { CerealLoop, MmCandy, Sprinkle, MarshmallowStar }

        private struct Topping
        {
            public ToppingKind Kind;
            public Vector2 BaseNorm;   // Normalized [0..1] screen position
            public float Size;
            public float Angle;
            public float SpinSpeed;
            public float BobSpeed;
            public float BobAmp;
            public float Phase;
            public Color Color;
            public float Alpha;
        }

        private static readonly Color[] LoopColors =
        {
            new(0.95f, 0.36f, 0.48f), // Strawberry pink
            new(0.97f, 0.56f, 0.18f), // Honey orange
            new(0.98f, 0.80f, 0.22f), // Lemon yellow
            new(0.32f, 0.78f, 0.52f), // Mint lime
            new(0.34f, 0.64f, 0.94f), // Blueberry sky
            new(0.68f, 0.44f, 0.88f), // Berry purple
        };

        private static readonly Color[] MmColors =
        {
            new(0.88f, 0.20f, 0.20f), // Red M&M
            new(0.18f, 0.50f, 0.88f), // Blue M&M
            new(0.98f, 0.76f, 0.12f), // Yellow M&M
            new(0.20f, 0.68f, 0.32f), // Green M&M
            new(0.95f, 0.46f, 0.12f), // Orange M&M
            new(0.42f, 0.24f, 0.14f), // Chocolate brown M&M
        };

        private static readonly Color[] SprinkleColors =
        {
            new(0.96f, 0.38f, 0.58f),
            new(0.28f, 0.76f, 0.88f),
            new(0.99f, 0.78f, 0.24f),
            new(0.46f, 0.82f, 0.48f),
            new(0.97f, 0.52f, 0.22f),
            new(0.72f, 0.48f, 0.92f),
        };

        private Topping[] _items = Array.Empty<Topping>();
        private Font _mFont;
        private float _time = 0f;
        private bool _animate = true;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            ClipContents = true;
            _animate = !string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);

            _mFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : ThemeDB.FallbackFont;

            var rng = new RandomNumberGenerator { Seed = 20261230 };
            const int total = 56;
            _items = new Topping[total];

            for (int i = 0; i < total; i++)
            {
                // Spread across the entire background with slightly more richness along the edges
                float nx = rng.RandfRange(0.02f, 0.98f);
                float ny = rng.RandfRange(0.03f, 0.97f);

                int roll = i % 14;
                ToppingKind kind;
                Color col;
                float size;
                float alpha;

                if (roll < 4)
                {
                    kind = ToppingKind.CerealLoop;
                    col = LoopColors[rng.RandiRange(0, LoopColors.Length - 1)];
                    size = rng.RandfRange(16f, 28f);
                    alpha = rng.RandfRange(0.28f, 0.44f);
                }
                else if (roll < 7)
                {
                    kind = ToppingKind.MmCandy;
                    col = MmColors[rng.RandiRange(0, MmColors.Length - 1)];
                    size = rng.RandfRange(13f, 20f);
                    alpha = rng.RandfRange(0.32f, 0.50f);
                }
                else if (roll < 12)
                {
                    kind = ToppingKind.Sprinkle;
                    col = SprinkleColors[rng.RandiRange(0, SprinkleColors.Length - 1)];
                    size = rng.RandfRange(12f, 21f);
                    alpha = rng.RandfRange(0.32f, 0.52f);
                }
                else
                {
                    kind = ToppingKind.MarshmallowStar;
                    col = (i % 3 == 0)
                        ? new Color(1.0f, 0.92f, 0.96f)
                        : (i % 3 == 1 ? new Color(0.90f, 0.98f, 0.94f) : new Color(1.0f, 0.98f, 0.88f));
                    size = rng.RandfRange(11f, 17f);
                    alpha = rng.RandfRange(0.45f, 0.68f);
                }

                _items[i] = new Topping
                {
                    Kind = kind,
                    BaseNorm = new Vector2(nx, ny),
                    Size = size,
                    Angle = rng.RandfRange(0f, Mathf.Tau),
                    SpinSpeed = rng.RandfRange(-0.22f, 0.22f),
                    BobSpeed = rng.RandfRange(0.55f, 1.15f),
                    BobAmp = rng.RandfRange(4f, 11f),
                    Phase = rng.RandfRange(0f, Mathf.Tau),
                    Color = col,
                    Alpha = alpha
                };
            }
        }

        public override void _Process(double delta)
        {
            if (!_animate) return;
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            Vector2 s = Size;
            if (s.X <= 4f || s.Y <= 4f) return;

            for (int i = 0; i < _items.Length; i++)
            {
                Topping it = _items[i];
                float dx = Mathf.Cos(_time * it.BobSpeed * 0.65f + it.Phase) * (it.BobAmp * 0.55f);
                float dy = Mathf.Sin(_time * it.BobSpeed + it.Phase) * it.BobAmp;
                Vector2 pos = new(it.BaseNorm.X * s.X + dx, it.BaseNorm.Y * s.Y + dy);
                float ang = it.Angle + _time * it.SpinSpeed;

                switch (it.Kind)
                {
                    case ToppingKind.CerealLoop:
                        DrawCerealLoop(pos, it.Size, it.Color, it.Alpha);
                        break;
                    case ToppingKind.MmCandy:
                        DrawMmCandy(pos, it.Size, ang, it.Color, it.Alpha);
                        break;
                    case ToppingKind.Sprinkle:
                        DrawSprinkle(pos, it.Size, ang, it.Color, it.Alpha);
                        break;
                    case ToppingKind.MarshmallowStar:
                        DrawMarshmallowStar(pos, it.Size, ang, it.Color, it.Alpha);
                        break;
                }
            }
        }

        private void DrawCerealLoop(Vector2 pos, float r, Color col, float alpha)
        {
            float ringWidth = r * 0.44f;
            // Soft drop shadow
            DrawArc(pos + new Vector2(2f, 3.5f), r, 0f, Mathf.Tau, 28, new Color(0.28f, 0.18f, 0.10f, alpha * 0.24f), ringWidth, true);
            // Main puffed ring
            DrawArc(pos, r, 0f, Mathf.Tau, 28, new Color(col.R, col.G, col.B, alpha), ringWidth, true);
            // Inner shade
            DrawArc(pos, r - ringWidth * 0.24f, 0f, Mathf.Tau, 24, new Color(col.R * 0.72f, col.G * 0.72f, col.B * 0.72f, alpha * 0.35f), ringWidth * 0.24f, true);
            // Glossy top-left icing highlight arc
            DrawArc(pos + new Vector2(-1f, -1f), r + ringWidth * 0.08f, Mathf.Pi * 1.08f, Mathf.Pi * 1.62f, 12, new Color(1f, 1f, 1f, alpha * 0.62f), ringWidth * 0.26f, true);
        }

        private void DrawMmCandy(Vector2 pos, float r, float angle, Color col, float alpha)
        {
            // Soft drop shadow
            DrawCircle(pos + new Vector2(2f, 3f), r, new Color(0.24f, 0.16f, 0.10f, alpha * 0.26f));
            // Candy shell disc
            DrawCircle(pos, r, new Color(col.R, col.G, col.B, alpha));
            // Slight rim darken for 3D pill feel
            DrawArc(pos, r - 1.2f, 0f, Mathf.Tau, 24, new Color(col.R * 0.68f, col.G * 0.68f, col.B * 0.68f, alpha * 0.38f), 2.2f, true);
            // Glossy top-left specular crescent
            DrawArc(pos, r * 0.68f, Mathf.Pi * 1.05f, Mathf.Pi * 1.55f, 10, new Color(1f, 1f, 1f, alpha * 0.58f), Mathf.Max(2.2f, r * 0.18f), true);
            // Tiny crisp white "m" centered inside
            if (_mFont != null)
            {
                int fontSize = Mathf.Max(10, Mathf.RoundToInt(r * 1.15f));
                DrawSetTransform(pos, angle, Vector2.One);
                DrawString(_mFont, new Vector2(-r * 0.44f, r * 0.36f), "m", HorizontalAlignment.Left, -1f, fontSize, new Color(1f, 1f, 1f, Mathf.Min(0.85f, alpha * 1.7f)));
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
        }

        private void DrawSprinkle(Vector2 pos, float len, float angle, Color col, float alpha)
        {
            float half = len * 0.5f;
            float thick = Mathf.Max(4.2f, len * 0.30f);
            float capR = thick * 0.5f;

            // Shadow
            DrawSetTransform(pos + new Vector2(1.5f, 2.5f), angle, Vector2.One);
            var shCol = new Color(0.28f, 0.18f, 0.10f, alpha * 0.22f);
            DrawLine(new Vector2(-half, 0f), new Vector2(half, 0f), shCol, thick, true);
            DrawCircle(new Vector2(-half, 0f), capR, shCol);
            DrawCircle(new Vector2(half, 0f), capR, shCol);

            // Candy pill
            DrawSetTransform(pos, angle, Vector2.One);
            var c = new Color(col.R, col.G, col.B, alpha);
            DrawLine(new Vector2(-half, 0f), new Vector2(half, 0f), c, thick, true);
            DrawCircle(new Vector2(-half, 0f), capR, c);
            DrawCircle(new Vector2(half, 0f), capR, c);

            // Specular sugar streak
            DrawLine(new Vector2(-half * 0.65f, -thick * 0.18f), new Vector2(half * 0.60f, -thick * 0.18f), new Color(1f, 1f, 1f, alpha * 0.55f), Mathf.Max(1.4f, thick * 0.24f), true);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        private void DrawMarshmallowStar(Vector2 pos, float r, float angle, Color col, float alpha)
        {
            const int points = 10;
            var poly = new Vector2[points];
            for (int i = 0; i < points; i++)
            {
                float rad = (i % 2 == 0) ? r : r * 0.48f;
                float a = angle + i * Mathf.Tau / points;
                poly[i] = pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
            }
            // Subtle outline + soft marshmallow fill
            DrawColoredPolygon(poly, new Color(col.R, col.G, col.B, alpha));
            var closed = new Vector2[points + 1];
            Array.Copy(poly, closed, points);
            closed[points] = poly[0];
            DrawPolyline(closed, new Color(0.90f, 0.78f, 0.68f, alpha * 0.55f), 1.6f, true);
        }
    }
}
