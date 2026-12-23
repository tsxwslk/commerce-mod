using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private readonly record struct Pulse(Vector2 Point, Color Tint, float Radius, bool Beam, float Start);
    private static readonly List<Pulse> effects = new();
    private static float previewTime;
    private static int previewRadius;

    private static void Animate(float elapsed)
    {
        previewTime -= elapsed;
        effects.RemoveAll(effect => clock - effect.Start >= 0.35f);
    }

    private static void Flash(Building h, Vector2 point, Color tint, float radius, bool beam = false)
    {
        if (effects.Count < 64 && Setting(h, "effects", Modes, 0) != 2)
            effects.Add(new Pulse(point, tint, radius * 64, beam, clock));
    }

    private static void Sound(Building h, string cue)
    {
        if (Enabled(h, "sounds")) Game1.playSound(cue);
    }

    private static void Line(SpriteBatch b, Vector2 start, Vector2 end, Color color, float width)
    {
        Vector2 d = end - start;
        b.Draw(Game1.staminaRect, start, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f),
            new Vector2(d.Length() + 1, width), SpriteEffects.None, 1);
    }

    private static void Ring(SpriteBatch b, Vector2 center, float radius, Color tint, int segments)
    {
        Vector2 last = center + Vector2.UnitX * radius;
        for (int i = 1; i <= segments; i++)
        {
            float angle = MathF.Tau * i / segments;
            Vector2 next = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            Line(b, last, next, tint, 4);
            last = next;
        }
    }

    private static void DrawEffects(SpriteBatch b, Vector2 start, Building h)
    {
        DrawPlot(b, h);
        Vector2 player = Game1.GlobalToLocal(Game1.viewport, Center(Game1.player.TilePoint.ToVector2()));
        if (previewTime > 0)
        {
            // A 30-tile boundary can be entirely offscreen. Animate a sweep towards it as well.
            Ring(b, player, previewRadius * 64, Color.Cyan, 144);
            Ring(b, player, previewRadius * 64 * (1 - previewTime % 1), Color.Cyan * 0.55f, 96);
        }
        int detail = Setting(h, "effects", Modes, 0);
        if (detail == 2) return;
        if (shieldTime > 0 && Enabled(h, Guard) && Enabled(h, "shield"))
        {
            Vector2 center = Game1.GlobalToLocal(Game1.viewport, Game1.player.StandingPixel.ToVector2()) - new Vector2(0, 48);
            Ring(b, center, 82 + MathF.Sin(clock * 6) * 4, Color.DeepSkyBlue, 32);
            if (detail == 0)
                for (int y = -76; y <= 76; y += 4)
                {
                    int dx = (int)MathF.Sqrt(6084 - y * y);
                    b.Draw(Game1.staminaRect, new Rectangle((int)center.X - dx, (int)center.Y + y, dx * 2, 4), Color.SkyBlue * 0.18f);
                }
        }
        foreach (Pulse pulse in effects)
        {
            float progress = (clock - pulse.Start) / 0.35f;
            Vector2 end = Game1.GlobalToLocal(Game1.viewport, pulse.Point);
            Color tint = pulse.Tint * (1 - progress);
            if (pulse.Beam && progress < 0.55f)
            {
                if (detail == 0 && pulse.Tint == Color.SpringGreen)
                {
                    // The fanned rays converge on each cut instead of flashing over the whole map.
                    var side = new Vector2(start.Y - end.Y, end.X - start.X);
                    if (side.LengthSquared() > 1)
                    {
                        side.Normalize();
                        for (int i = -2; i <= 2; i++)
                            Line(b, start, end + side * (i * 26 * (1 - progress)), tint * 0.35f, 4);
                    }
                }
                Line(b, start, end, tint * 0.75f, 6);
                Line(b, start, end, Color.White * (1 - progress), 2);
            }
            if (pulse.Radius > 0 && (detail == 0 || pulse.Radius >= 256))
                Ring(b, end, pulse.Radius * progress, tint, pulse.Radius > 200 ? 48 : 16);
            b.Draw(Game1.staminaRect, new Rectangle((int)end.X - 6, (int)end.Y - 6, 12, 12), tint);
            if (detail == 0)
                for (int i = 0; i < 6; i++)
                {
                    float a = i * MathF.Tau / 6 + pulse.Start;
                    Vector2 p = end + new Vector2(MathF.Cos(a), MathF.Sin(a) - 0.6f) * (progress * 52);
                    b.Draw(Game1.staminaRect, new Rectangle((int)p.X, (int)p.Y, 6, 6), tint);
                }
        }
    }
}
