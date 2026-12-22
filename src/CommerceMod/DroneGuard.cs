using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Monsters;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private const int GuardDamage = 80;
    private const float GuardInterval = 0.5f;
    private static float guardCooldown;
    private static float scanCooldown;

    // damageMonster is an area attack. Use the selected monster's own defense / special
    // death logic and the game's kill handler, without hitting overlapping bystanders.
    private static readonly Action<GameLocation, Farmer, Monster, Rectangle, bool> OnMonsterKilled =
        AccessTools.MethodDelegate<Action<GameLocation, Farmer, Monster, Rectangle, bool>>(
            AccessTools.DeclaredMethod(typeof(GameLocation), "onMonsterKilled"));

    private static bool Protect(Building h, GameLocation map, Farmer player, float elapsed)
    {
        guardCooldown = Math.Max(0, guardCooldown - elapsed);
        scanCooldown -= elapsed;
        if (!Enabled(h, Guard) || map is SlimeHutch || Energy(h) == 0)
            return false;
        if (guardCooldown > CooldownTolerance)
            return true;
        if (scanCooldown > 0 && workCooldown > CooldownTolerance)
            return false;

        Monster? target = null;
        float nearest = Radius * 64 * Radius * 64;
        Vector2 center = player.GetBoundingBox().Center.ToVector2();
        foreach (NPC npc in map.characters)
        {
            if (npc is not Monster { IsMonster: true, IsInvisible: false, Health: > 0, DamageToFarmer: > 0 } enemy
                || enemy.isInvincible() || enemy is Bat { Age: 789 } or Mummy { reviveTimer.Value: > 0 } or Bug { isArmoredBug.Value: true }
                || enemy is RockCrab crab && !crab.shellGone.Value && crab.Sprite.currentFrame % 4 == 0)
                continue;
            // Hatched slimes can also be first-generation, even outside a hutch.
            if (enemy is GreenSlime slime && (!slime.firstGeneration.Value || map is not (MineShaft or VolcanoDungeon or Woods or BugLand)))
                continue;
            Rectangle box = enemy.GetBoundingBox();
            float distance = Vector2.DistanceSquared(center, box.Center.ToVector2());
            if (distance > nearest || !enemy.TakesDamageFromHitbox(box))
                continue;
            target = enemy;
            nearest = distance;
        }
        if (target == null)
        {
            scanCooldown = 0.08f;
            return false;
        }

        guardCooldown = GuardInterval;
        Rectangle bounds = target.GetBoundingBox();
        Vector2 push = target.Slipperiness == -1 ? Vector2.Zero : Utility.getAwayFromPlayerTrajectory(bounds, player) * 0.6f;
        int before = target.Health;
        target.currentLocation ??= map;
        int damage = target.takeDamage(GuardDamage, (int)push.X, (int)push.Y, false, 0, player);
        if (damage <= 0 || (target.Health >= before && target is not Mummy { reviveTimer.Value: > 0 }))
            return true;

        Vector2 impact = bounds.Center.ToVector2();
        Spend(h, 1, impact, Color.OrangeRed);
        map.removeDamageDebris(target);
        map.debris.Add(new Debris(damage, impact + new Vector2(16, 0), Color.Orange, 1f, target));
        if (target.Health <= 0)
        {
            if (map.characters.Contains(target))
                OnMonsterKilled(map, player, target, bounds, false);
        }
        else
            target.setInvincibleCountdown(225);
        return true;
    }
}
