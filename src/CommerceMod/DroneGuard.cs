using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Monsters;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private static bool shieldAvailable;
    private static float guardTimer, empCooldown, shieldCooldown, shieldTime;
    private static readonly Action<GameLocation, Farmer, Monster, Rectangle, bool> OnMonsterKilled =
        AccessTools.MethodDelegate<Action<GameLocation, Farmer, Monster, Rectangle, bool>>(
            AccessTools.DeclaredMethod(typeof(GameLocation), "onMonsterKilled"));

    // Intercept the final health subtraction, AFTER vanilla parry, immunity, RNG and defense,
    // but BEFORE trinkets, the Phoenix Ring or fainting. Never turn on global invincibility.
    private static IEnumerable<CodeInstruction> InterceptDamage(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        shieldAvailable = false;
        var code = instructions.ToList();
        var health = AccessTools.Field(typeof(Farmer), nameof(Farmer.health));
        for (int i = 0; i + 7 < code.Count; i++)
        {
            if (!code[i].IsLdarg(0) || !code[i + 1].LoadsConstant(0) || !code[i + 2].IsLdarg(0)
                || !code[i + 3].LoadsField(health) || !code[i + 4].IsLdarg(1) || code[i + 5].opcode != OpCodes.Sub
                || !code[i + 7].StoresField(health)) continue;
            Label normal = generator.DefineLabel();
            var start = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[i]);
            code[i].labels.Add(normal);
            code.InsertRange(i, new[]
            {
                start, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_3),
                CodeInstruction.Call(typeof(CompanionDrone), nameof(Shield)), new CodeInstruction(OpCodes.Brfalse, normal),
                new CodeInstruction(OpCodes.Ret)
            });
            shieldAvailable = true;
            break;
        }
        return code;
    }

    private static bool Shield(Farmer player, int damage, Monster? damager)
    {
        if (damager == null || player != Game1.player || flightMap == null || player.currentLocation != flightMap
            || Game1.eventUp || Game1.isFestival() || player.health <= 0 || Hangar is not Building h || !Flying(h)
            || !Enabled(h, Guard) || !Enabled(h, "shield")) return false;
        if (shieldTime > 0) return true;
        if (shieldCooldown > 0 || player.health - damage >= player.maxHealth * 0.35f || Energy(h) < 50) return false;
        shieldTime = 5;
        shieldCooldown = 30;
        Spend(h, 50, Job.Guard, 0);
        Sound(h, "yoba");
        return true;
    }

    private static bool Hostile(GameLocation map, Monster enemy)
    {
        if (!enemy.IsMonster || enemy.IsInvisible || enemy.Health <= 0 || enemy.DamageToFarmer <= 0 || enemy.isInvincible()
            || enemy is Bat { Age: 789 } or Mummy { reviveTimer.Value: > 0 } or Bug { isArmoredBug.Value: true }
            || enemy is RockCrab crab && !crab.shellGone.Value && crab.Sprite.currentFrame % 4 == 0) return false;
        if (enemy is GreenSlime slime && (!slime.firstGeneration.Value || map is not (MineShaft or VolcanoDungeon or Woods or BugLand)))
            return false;
        return enemy.TakesDamageFromHitbox(enemy.GetBoundingBox());
    }

    private static void Protect(Building h, GameLocation map, Farmer player, float elapsed)
    {
        shieldCooldown = Math.Max(0, shieldCooldown - elapsed);
        shieldTime = Math.Max(0, shieldTime - elapsed);
        empCooldown = Math.Max(0, empCooldown - elapsed);
        if (!Due(ref guardTimer, elapsed, 0.25f) || !Enabled(h, Guard) || map is SlimeHutch || Energy(h) == 0) return;
        int range = Radius(h, Guard);
        Vector2 center = player.GetBoundingBox().Center.ToVector2();
        if (map.characters.Count == 0) return;
        var targets = new List<(Monster Enemy, Vector2 Point, float Distance)>();
        foreach (NPC npc in map.characters)
        {
            if (npc is not Monster enemy || !Hostile(map, enemy)) continue;
            Vector2 point = enemy.GetBoundingBox().Center.ToVector2();
            float distance = Vector2.DistanceSquared(center, point) / (64 * 64);
            if (distance <= range * range) targets.Add((enemy, point, distance));
        }
        if (targets.Count == 0) return;
        if (Enabled(h, "emp") && empCooldown <= 0 && Energy(h) >= 15 && targets.Count(t => t.Distance <= 64) >= 3)
        {
            int hits = 0;
            foreach (var t in targets)
                if (t.Distance <= 100 && Hit(map, player, t.Enemy, 500, true)) hits++;
            if (hits > 0)
            {
                empCooldown = 3;
                Spend(h, 15, Job.Guard, hits);
                Flash(h, center, Color.MediumPurple, 10);
                Sound(h, "thunder_small");
            }
        }
        if (!Enabled(h, "laser")) return;
        var impacts = new List<Vector2>(6);
        foreach (var t in targets.OrderBy(t => t.Distance <= 4 ? 0 : t.Enemy.isGlider.Value ? 1 : 2).ThenBy(t => t.Distance))
        {
            if (impacts.Count == 6 || Energy(h) == 0) break;
            if (!Hit(map, player, t.Enemy, Game1.random.Next(4) == 0 ? 400 : 200, false)) continue;
            Spend(h, 1, Job.Guard);
            impacts.Add(t.Point);
            Flash(h, t.Point, Color.OrangeRed, 3, true);
        }
        // Splash once per additional enemy; do not let six overlapping beams multiply damage.
        foreach (var t in targets)
            if (impacts.Any(p => Vector2.DistanceSquared(t.Point, p) <= 9 * 64 * 64) && Hit(map, player, t.Enemy, 100, false))
                today[(int)Job.Guard]++;
    }

    private static bool Hit(GameLocation map, Farmer player, Monster target, int power, bool emp)
    {
        if (!map.characters.Contains(target) || !Hostile(map, target)) return false;
        Rectangle bounds = target.GetBoundingBox();
        Vector2 push = target.Slipperiness == -1 ? Vector2.Zero : Utility.getAwayFromPlayerTrajectory(bounds, player) * (emp ? 1.5f : 0.6f);
        int before = target.Health;
        target.currentLocation ??= map;
        int damage = target.takeDamage(power, (int)push.X, (int)push.Y, false, 0, player);
        if (damage <= 0 || (target.Health >= before && target is not Mummy { reviveTimer.Value: > 0 })) return false;
        map.removeDamageDebris(target);
        map.debris.Add(new Debris(damage, bounds.Center.ToVector2() + new Vector2(16, 0), Color.Orange, 1f, target));
        if (target.Health <= 0)
        {
            if (map.characters.Contains(target)) OnMonsterKilled(map, player, target, bounds, false);
        }
        else
        {
            target.setInvincibleCountdown(200);
            if (emp) target.stunTime.Value = Math.Max(target.stunTime.Value, 750);
        }
        return true;
    }
}
