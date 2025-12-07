using BTD_Mod_Helper;
using BTD_Mod_Helper.Api.Components;
using BTD_Mod_Helper.Api.ModOptions;
using BTD_Mod_Helper.Extensions;
using HarmonyLib;
using Il2CppAssets.Scripts.Models;
using Il2CppAssets.Scripts.Models.Bloons;
using Il2CppAssets.Scripts.Models.Bloons.Behaviors;
using Il2CppAssets.Scripts.Models.Towers;
using Il2CppAssets.Scripts.Models.Towers.Behaviors.Emissions;
using Il2CppAssets.Scripts.Models.Towers.Filters;
using Il2CppAssets.Scripts.Models.Towers.Projectiles;
using Il2CppAssets.Scripts.Models.Towers.Projectiles.Behaviors;
using Il2CppAssets.Scripts.Simulation.Bloons;
using Il2CppAssets.Scripts.Simulation.Objects;
using Il2CppAssets.Scripts.Simulation.Towers.Projectiles;
using Il2CppAssets.Scripts.Simulation.Towers.Projectiles.Behaviors;
using Il2CppAssets.Scripts.Unity;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppNinjaKiwi.Common.ResourceUtils;
using MelonLoader;
using UnityEngine;
using System.Collections.Generic;

[assembly: MelonInfo(typeof(ContagionProjectiles.ContagionProjectilesMod), ContagionProjectiles.ModHelperData.Name, ContagionProjectiles.ModHelperData.Version, ContagionProjectiles.ModHelperData.Author)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]

namespace ContagionProjectiles;

public class ContagionProjectilesMod : BloonsTD6Mod
{
    public const string ContagionMutationId = "ContagionInfection";

    private static AddBehaviorToBloonModel cachedInfectionBehavior;
    private static AddBehaviorToBloonModel.Mutator cachedMutator;
    private static GameModel lastGameModel;
    private static ModHelperPanel toggleRoot;
    private static ModHelperPanel menuPanel;
    private static bool menuBuilt;
    private static bool needsRebuild;
    private static float lastChangeTime;
    private static readonly HashSet<int> infectedThisFrame = new();
    private static int lastFrame;
    private static int infectionDepth;
    private const int MaxInfectionDepth = 10;

    public static readonly ModSettingBool Enabled = new(true) { displayName = "Enabled" };
    public static readonly ModSettingHotkey ToggleKey = new(KeyCode.F8) { displayName = "Toggle Hotkey" };
    public static readonly ModSettingInt ProjectileDamage = new(5) { displayName = "Contagion Damage", min = 1, max = 100 };
    public static readonly ModSettingInt ProjectilePierce = new(3) { displayName = "Contagion Pierce", min = 1, max = 100 };
    public static readonly ModSettingInt ProjectileSpeed = new(80) { displayName = "Contagion Speed", min = 1, max = 500 };
    public static readonly ModSettingInt EmittedProjectiles = new(2) { displayName = "Projectiles Emitted", min = 1, max = 12 };
    public static readonly ModSettingFloat FiringInterval = new(1f) { displayName = "Firing Interval (s)", min = 0.1f, max = 5f };
    public static readonly ModSettingString TargetPriority = new(TargetType.First) { displayName = "Target Priority" };

    public override void OnUpdate()
    {
        if (ToggleKey.JustPressed())
        {
            Enabled.SetValueAndSave(!Enabled);
            Game.instance.ShowMessage(Enabled ? "Contagion: ON" : "Contagion: OFF", 2f);
            UpdateMenuVisibility();
        }

        if (!menuBuilt && InGame.instance != null) TryBuildMenu();
        if (needsRebuild && Time.time - lastChangeTime >= 0.25f) RebuildCached();
    }

    private static void UpdateMenuVisibility()
    {
        var enabled = (bool)Enabled;
        if (toggleRoot != null) toggleRoot.gameObject.SetActive(enabled);
        if (menuPanel != null && !enabled) menuPanel.gameObject.SetActive(false);
    }

    public override void OnNewGameModel(GameModel gameModel)
    {
        menuBuilt = false;
        toggleRoot = null;
        menuPanel = null;
        lastGameModel = gameModel;
        RebuildCached();
        if (Enabled) ApplyToAllProjectiles(gameModel);
    }

    public override void OnProjectileCreated(Projectile projectile, Entity entity, Model modelToUse)
    {
        if (!Enabled || cachedInfectionBehavior == null) return;
        if (projectile?.projectileModel == null) return;

        var model = projectile.projectileModel;
        if (model.GetDamageModel() == null) return;
        if (model.name.Contains("Contagion")) return;
        if (model.HasBehavior<AddBehaviorToBloonModel>()) return;

        var behavior = cachedInfectionBehavior.Duplicate();
        model.AddBehavior(behavior);
        EnsureCollision(model, behavior.collisionPass);
        model.radius = System.Math.Max(model.radius, 2f);
    }

    internal static void ApplyInfectionToBloon(Bloon bloon)
    {
        if (!Enabled || bloon == null || cachedMutator == null) return;
        if (bloon.IsMutatedBy(ContagionMutationId)) return;
        if (infectionDepth >= MaxInfectionDepth) return;

        if (Time.frameCount != lastFrame)
        {
            lastFrame = Time.frameCount;
            infectedThisFrame.Clear();
            infectionDepth = 0;
        }

        if (!infectedThisFrame.Add(bloon.Id.GetHashCode())) return;

        infectionDepth++;
        try
        {
            bloon.AddMutator(cachedMutator, -1, true, true, false, true, false, false, false, -1, false, false);
        }
        finally
        {
            infectionDepth--;
        }
    }

    private static void RebuildCached()
    {
        if (lastGameModel == null) return;
        needsRebuild = false;
        cachedInfectionBehavior = BuildInfectionBehavior(lastGameModel);
        cachedMutator = new AddBehaviorToBloonModel.Mutator(
            cachedInfectionBehavior.behaviors, ContagionMutationId, cachedInfectionBehavior.overlayType,
            true, false, 0, 0, false, true);
    }

    internal static void TryBuildMenu()
    {
        if (menuBuilt) return;
        var ui = InGame.instance?.GetInGameUI();
        if (ui == null) return;

        var sprite = BTD_Mod_Helper.Api.ModContent.GetSpriteReference<ContagionProjectilesMod>("Icon").guidRef;
        toggleRoot = ui.AddModHelperPanel(new Info("ContagionToggleRoot", 0, -60, 420, 420, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), "Ui[BlueInsertPanel]");
        var toggleButton = ModHelperButton.Create(new Info("ContagionToggle", 0, 0, 380, 380), sprite, null);
        toggleButton.Button.onClick.AddListener(() => { if (menuPanel != null) menuPanel.SetActive(!menuPanel.gameObject.activeSelf); });
        toggleRoot.Add(toggleButton);
        toggleButton.AddText(new Info("Label1", 0, -140, 380, 120), "Contagion", 56);
        toggleButton.AddText(new Info("Label2", 0, 10, 380, 120), "Config", 56);

        menuPanel = ui.AddModHelperPanel(new Info("ContagionMenu", 0, -480, 1300, 1050, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), "Ui[BlueInsertPanel]");
        menuPanel.SetActive(false);

        var y = -150f;
        AddRow(menuPanel, y, "Damage", () => ((int)ProjectileDamage).ToString(), -1, 1, v => ProjectileDamage.SetValue((long)Mathf.Clamp((int)ProjectileDamage + v, 1, 100)));
        AddRow(menuPanel, y - 135, "Pierce", () => ((int)ProjectilePierce).ToString(), -1, 1, v => ProjectilePierce.SetValue((long)Mathf.Clamp((int)ProjectilePierce + v, 1, 100)));
        AddRow(menuPanel, y - 270, "Speed", () => ((int)ProjectileSpeed).ToString(), -5, 5, v => ProjectileSpeed.SetValue((long)Mathf.Clamp((int)ProjectileSpeed + v, 1, 500)));
        AddRow(menuPanel, y - 405, "Projectiles", () => ((int)EmittedProjectiles).ToString(), -1, 1, v => EmittedProjectiles.SetValue((long)Mathf.Clamp((int)EmittedProjectiles + v, 1, 12)));
        AddRow(menuPanel, y - 540, "Interval", () => $"{(float)FiringInterval:0.00}", -0.1f, 0.1f, v => FiringInterval.SetValue(System.Math.Round(Mathf.Clamp((float)FiringInterval + v, 0.1f, 5f), 2)));
        AddTargetRow(menuPanel, y - 675);

        menuBuilt = true;
        UpdateMenuVisibility();
    }

    private static void AddRow(ModHelperPanel parent, float y, string label, System.Func<string> getValue, float decVal, float incVal, System.Action<float> apply)
    {
        var row = parent.AddPanel(new Info(label + "Row", 0, y, 1100, 120, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), null);
        row.AddText(new Info("Label", -420, 0, 360, 100), label, 58);

        var valueText = row.AddText(new Info("Value", 140, 0, 280, 100), getValue(), 52);

        var minus = ModHelperButton.Create(new Info("Minus", -200, 0, 140, 110), null, null);
        minus.Button.onClick.AddListener(() => { apply(decVal); valueText.Text.text = getValue(); ScheduleRebuild(); });
        row.Add(minus);
        minus.AddText(new Info("MinusText", 0, 0, 140, 110), "-", 50);

        var plus = ModHelperButton.Create(new Info("Plus", 480, 0, 140, 110), null, null);
        plus.Button.onClick.AddListener(() => { apply(incVal); valueText.Text.text = getValue(); ScheduleRebuild(); });
        row.Add(plus);
        plus.AddText(new Info("PlusText", 0, 0, 140, 110), "+", 50);
    }

    private static void AddTargetRow(ModHelperPanel parent, float y)
    {
        var options = new[] { TargetType.First, TargetType.Last, TargetType.Strong, TargetType.Close, TargetType.Far, TargetType.Random };
        var row = parent.AddPanel(new Info("TargetRow", 0, y, 1100, 120, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), null);
        row.AddText(new Info("Label", -420, 0, 360, 100), "Target", 58);

        var valueText = row.AddText(new Info("Value", 140, 0, 280, 100), (string)TargetPriority, 52);

        System.Action<int> cycle = dir =>
        {
            var idx = System.Array.IndexOf(options, (string)TargetPriority);
            idx = (idx < 0 ? 0 : idx) + dir;
            idx = (idx % options.Length + options.Length) % options.Length;
            TargetPriority.SetValue(options[idx]);
            valueText.Text.text = options[idx];
            ScheduleRebuild();
        };

        var minus = ModHelperButton.Create(new Info("Minus", -200, 0, 140, 110), null, null);
        minus.Button.onClick.AddListener(() => cycle(-1));
        row.Add(minus);
        minus.AddText(new Info("MinusText", 0, 0, 140, 110), "<", 50);

        var plus = ModHelperButton.Create(new Info("Plus", 480, 0, 140, 110), null, null);
        plus.Button.onClick.AddListener(() => cycle(1));
        row.Add(plus);
        plus.AddText(new Info("PlusText", 0, 0, 140, 110), ">", 50);
    }

    private static void ScheduleRebuild()
    {
        needsRebuild = true;
        lastChangeTime = Time.time;
    }

    private void ApplyToAllProjectiles(GameModel gameModel)
    {
        foreach (var tower in gameModel.towers)
        {
            if (tower.isParagon) continue;
            foreach (var projectile in tower.GetDescendants<ProjectileModel>().ToList())
            {
                if (projectile.GetDamageModel() == null || projectile.name.Contains("Contagion")) continue;
                if (projectile.HasBehavior<AddBehaviorToBloonModel>()) continue;

                var behavior = cachedInfectionBehavior.Duplicate();
                projectile.AddBehavior(behavior);
                EnsureCollision(projectile, behavior.collisionPass);
                projectile.radius = System.Math.Max(projectile.radius, 2f);
                projectile.ApplyDisplay<ContagionProjectileDisplay>();
            }
        }
    }

    private static void EnsureCollision(ProjectileModel model, int pass = 0)
    {
        if (model.collisionPasses == null)
        {
            model.collisionPasses = new[] { -1, 0, 1, pass };
            return;
        }

        var passes = new HashSet<int>(model.collisionPasses) { -1, 0, pass };
        model.collisionPasses = new List<int>(passes).ToArray();
    }

    private static AddBehaviorToBloonModel BuildInfectionBehavior(GameModel gameModel)
    {
        var contagionProjectile = CreateContagionProjectile(gameModel);

        var emission = new ArcEmissionModel("ArcEmission_Contagion", (int)EmittedProjectiles, 0, 180,
            new Il2CppReferenceArray<EmissionBehaviorModel>(0), true, false);

        var emitModel = new ProjectileOverTimeModel("POTM_Contagion", contagionProjectile, emission,
            (float)FiringInterval, new PrefabReference(), 1f, false, default, true, 0, true, false);

        var glueOverlay = gameModel.GetTower(TowerType.GlueGunner, 5, 0, 0)
            .GetWeapon().projectile.GetBehavior<AddBehaviorToBloonModel>().overlayType;

        return new AddBehaviorToBloonModel("ABTBM_Contagion", ContagionMutationId, float.MaxValue, 999, null,
            new Il2CppReferenceArray<FilterModel>(0), new Il2CppReferenceArray<BloonBehaviorModel>(new[] { emitModel }),
            glueOverlay, true, false, true, false, 0, false, 0, null, false, 1f, true)
        {
            collisionPass = 0,
            lifespanFrames = int.MaxValue,
            dontRemoveOnBloonDegrade = true,
            mutators = new Il2CppSystem.Collections.Generic.Dictionary<Il2CppAssets.Scripts.ObjectId, AddBehaviorToBloonModel.Mutator>()
        };
    }

    private static ProjectileModel CreateContagionProjectile(GameModel gameModel)
    {
        var projectile = gameModel.GetTower(TowerType.NinjaMonkey, 0, 0, 1).GetWeapon().projectile.Duplicate();
        projectile.name = "ContagionProjectile";
        projectile.radius = 6f;
        projectile.pierce = ProjectilePierce;
        projectile.filters = new Il2CppReferenceArray<FilterModel>(0);

        if (projectile.GetDamageModel() is { } damage)
        {
            damage.damage = ProjectileDamage;
            damage.immuneBloonProperties = Il2Cpp.BloonProperties.None;
        }

        if (projectile.GetBehavior<TravelStraitModel>() is { } travel)
        {
            travel.Lifespan = 999f;
            travel.Speed = ProjectileSpeed;
        }

        if (projectile.GetBehavior<TrackTargetModel>() is { } tracker)
        {
            tracker.distance = 9999f;
            tracker.trackNewTargets = true;
            tracker.constantlyAquireNewTarget = true;
            tracker.maxSeekAngle = 360f;
            tracker.ignoreSeekAngle = true;
            tracker.TurnRate = 540f;
        }

        projectile.RemoveBehaviors<AddBehaviorToBloonModel>();

        EnsureCollision(projectile);
        projectile.ApplyDisplay<ContagionProjectileDisplay>();
        projectile.AddBehavior(new RetargetOnContactModel("Retarget_Contagion", 9999f, 0, 0, (string)TargetPriority, 0, false));

        return projectile;
    }
}

[HarmonyPatch(typeof(Projectile), nameof(Projectile.CollideBloon))]
internal static class ContagionSpreadPatch
{
    [HarmonyPostfix]
    internal static void Postfix(Projectile __instance, Bloon bloon, bool __result)
    {
        if (!__result) return;
        if (__instance?.projectileModel?.name != "ContagionProjectile") return;
        ContagionProjectilesMod.ApplyInfectionToBloon(bloon);
    }
}

[HarmonyPatch(typeof(InGame), nameof(InGame.StartMatch))]
internal static class ContagionMenuBuilder
{
    [HarmonyPostfix]
    internal static void Postfix() => ContagionProjectilesMod.TryBuildMenu();
}

[HarmonyPatch(typeof(AddBehaviorToBloon), nameof(AddBehaviorToBloon.Collide))]
internal static class ContagionTogglePatch
{
    [HarmonyPrefix]
    internal static bool Prefix(AddBehaviorToBloon __instance)
    {
        if (__instance?.addBehaviorToBloonModel == null) return true;
        if (__instance.addBehaviorToBloonModel.mutationId != ContagionProjectilesMod.ContagionMutationId) return true;
        return ContagionProjectilesMod.Enabled;
    }
}
