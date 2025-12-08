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
using Il2CppAssets.Scripts.Models.Towers.Projectiles;
using Il2CppAssets.Scripts.Models.Towers.Projectiles.Behaviors;
using Il2CppAssets.Scripts.Simulation.Bloons;
using Il2CppAssets.Scripts.Simulation.Towers.Projectiles;
using Il2CppAssets.Scripts.Unity;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(ContagionProjectilesHarmony.ContagionProjectilesMod), ContagionProjectilesHarmony.ModHelperData.Name, ContagionProjectilesHarmony.ModHelperData.Version, ContagionProjectilesHarmony.ModHelperData.Author)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]

namespace ContagionProjectilesHarmony;

/// <summary>
/// Option B: Doombubbles minimalistic style
/// Uses CarryProjectileModel (native game behavior) with live value updates via Harmony
/// </summary>
public class ContagionProjectilesMod : BloonsTD6Mod
{
    const string MutationId = "ContagionInfection";
    static AddBehaviorToBloonModel cachedBehavior;
    static AddBehaviorToBloonModel.Mutator cachedMutator;
    static GameModel gm;
    static ModHelperPanel toggleRoot, menuPanel;
    static bool menuBuilt;

    public static readonly ModSettingBool Enabled = new(true) { displayName = "Enabled" };
    public static readonly ModSettingHotkey ToggleKey = new(KeyCode.F8) { displayName = "Toggle Hotkey" };
    public static readonly ModSettingInt Damage = new(5) { displayName = "Damage", min = 1, max = 100 };
    public static readonly ModSettingInt Pierce = new(3) { displayName = "Pierce", min = 1, max = 100 };
    public static readonly ModSettingInt Speed = new(80) { displayName = "Speed", min = 1, max = 500 };
    public static readonly ModSettingInt Count = new(2) { displayName = "Projectiles", min = 1, max = 12 };
    public static readonly ModSettingInt Interval = new(60) { displayName = "Interval (frames)", min = 10, max = 300 };

    public override void OnUpdate()
    {
        if (ToggleKey.JustPressed())
        {
            Enabled.SetValueAndSave(!Enabled);
            Game.instance.ShowMessage(Enabled ? "Contagion: ON" : "Contagion: OFF", 2f);
            toggleRoot?.gameObject.SetActive(Enabled);
            if (!Enabled) menuPanel?.gameObject.SetActive(false);
        }
        if (!menuBuilt && InGame.instance != null) BuildMenu();
    }

    public override void OnNewGameModel(GameModel gameModel)
    {
        gm = gameModel;
        menuBuilt = false;
        toggleRoot = menuPanel = null;
        BuildCache();
        if (!Enabled || cachedBehavior == null) return;

        // Add infection behavior to all damaging projectiles
        foreach (var t in gm.towers)
        {
            if (t.isParagon) continue;
            foreach (var p in t.GetDescendants<ProjectileModel>().ToList())
            {
                if (p.GetDamageModel() == null) continue;
                if (p.name?.Contains("Contagion") == true) continue;
                if (p.HasBehavior<AddBehaviorToBloonModel>()) continue;
                p.AddBehavior(cachedBehavior.Duplicate());
            }
        }
    }

    static void BuildCache()
    {
        if (gm == null) return;

        // Clone ninja shuriken as base projectile
        var proj = gm.GetTower(TowerType.NinjaMonkey, 0, 0, 1).GetWeapon().projectile.Duplicate();
        proj.name = "ContagionProjectile";
        proj.pierce = Pierce;
        proj.GetDamageModel().damage = Damage;
        proj.GetDamageModel().immuneBloonProperties = Il2Cpp.BloonProperties.None;
        proj.GetBehavior<TravelStraitModel>().Speed = Speed;
        proj.GetBehavior<TravelStraitModel>().Lifespan = 3f;
        proj.GetBehavior<TrackTargetModel>().distance = 999f;
        proj.GetBehavior<TrackTargetModel>().TurnRate = 180f;
        proj.RemoveBehaviors<AddBehaviorToBloonModel>();
        proj.ApplyDisplay<ContagionProjectileDisplay>();

        // Here I try Doombubbles style: Use native CarryProjectileModel
        var carry = new CarryProjectileModel(
            "ContagionCarry",
            proj,
            new ArcEmissionModel("Arc", Count, 0, 360f, null, true, false),
            default
        );

        // Clone AddBehaviorToBloonModel from Glue Gunner
        cachedBehavior = gm.GetTower(TowerType.GlueGunner, 5, 0, 0)
            .GetWeapon().projectile.GetBehavior<AddBehaviorToBloonModel>().Duplicate();
        cachedBehavior.mutationId = MutationId;
        cachedBehavior.lifespan = float.MaxValue;
        cachedBehavior.lifespanFrames = int.MaxValue;
        cachedBehavior.layers = 999;
        cachedBehavior.behaviors = new Il2CppReferenceArray<BloonBehaviorModel>(new BloonBehaviorModel[] { carry });

        // Build mutator for spreading infection
        cachedMutator = new AddBehaviorToBloonModel.Mutator(
            cachedBehavior.behaviors,
            MutationId,
            cachedBehavior.overlayType,
            true, false, 0, 0, false, true
        );
    }

    #region UI
    static void BuildMenu()
    {
        if (menuBuilt) return;
        var ui = InGame.instance?.GetInGameUI();
        if (ui == null) return;

        var icon = BTD_Mod_Helper.Api.ModContent.GetSpriteReference<ContagionProjectilesMod>("Icon").guidRef;
        toggleRoot = ui.AddModHelperPanel(new Info("CRoot", 0, -60, 420, 420, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), "Ui[BlueInsertPanel]");
        var btn = ModHelperButton.Create(new Info("CBtn", 0, 0, 380, 380), icon, null);
        btn.Button.onClick.AddListener(() => menuPanel?.SetActive(!menuPanel.gameObject.activeSelf));
        toggleRoot.Add(btn);
        btn.AddText(new Info("L1", 0, -140, 380, 120), "Contagion", 56);
        btn.AddText(new Info("L2", 0, 10, 380, 120), "Config", 56);

        menuPanel = ui.AddModHelperPanel(new Info("CMenu", 0, -480, 1300, 850, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), "Ui[BlueInsertPanel]");
        menuPanel.SetActive(false);

        float y = -150f;
        Row(menuPanel, y, "Damage", () => $"{(int)Damage}", v => Damage.SetValue((long)Mathf.Clamp(Damage + v, 1, 100)), 1);
        Row(menuPanel, y - 135, "Pierce", () => $"{(int)Pierce}", v => Pierce.SetValue((long)Mathf.Clamp(Pierce + v, 1, 100)), 1);
        Row(menuPanel, y - 270, "Speed", () => $"{(int)Speed}", v => Speed.SetValue((long)Mathf.Clamp(Speed + v, 1, 500)), 5);
        Row(menuPanel, y - 405, "Count", () => $"{(int)Count}", v => Count.SetValue((long)Mathf.Clamp(Count + v, 1, 12)), 1);
        Row(menuPanel, y - 540, "Interval", () => $"{(int)Interval}f", v => Interval.SetValue((long)Mathf.Clamp(Interval + v, 10, 300)), 10);

        menuBuilt = true;
        toggleRoot?.gameObject.SetActive(Enabled);
    }

    static void Row(ModHelperPanel p, float y, string lbl, System.Func<string> get, System.Action<float> set, float step)
    {
        var r = p.AddPanel(new Info(lbl, 0, y, 1100, 120, new Vector2(0.5f, 1), new Vector2(0.5f, 1)), null);
        r.AddText(new Info("L", -420, 0, 360, 100), lbl, 58);
        var v = r.AddText(new Info("V", 140, 0, 280, 100), get(), 52);
        var m = ModHelperButton.Create(new Info("M", -200, 0, 140, 110), null, null);
        m.Button.onClick.AddListener(() => { set(-step); v.Text.text = get(); });
        r.Add(m);
        m.AddText(new Info("T", 0, 0, 140, 110), "-", 50);
        var pl = ModHelperButton.Create(new Info("P", 480, 0, 140, 110), null, null);
        pl.Button.onClick.AddListener(() => { set(step); v.Text.text = get(); });
        r.Add(pl);
        pl.AddText(new Info("T", 0, 0, 140, 110), "+", 50);
    }
    #endregion
}


// SO for Doombubbles style: Patch the native CarryProjectile.Emit for timing control
[HarmonyPatch(typeof(Il2CppAssets.Scripts.Simulation.Bloons.Behaviors.CarryProjectile), nameof(Il2CppAssets.Scripts.Simulation.Bloons.Behaviors.CarryProjectile.Emit))]
static class CarryEmitPatch
{
    static readonly System.Collections.Generic.Dictionary<int, int> lastEmit = new();

    [HarmonyPrefix]
    static bool Prefix(Il2CppAssets.Scripts.Simulation.Bloons.Behaviors.CarryProjectile __instance)
    {
        if (__instance?.carryProjectileModel?.name != "ContagionCarry") return true;

        int id = __instance.bloon?.Id.IsValid == true ? __instance.bloon.Id.GetHashCode() : 0;
        int now = InGame.instance?.GetSimulation()?.time.elapsed ?? 0;

        if (!lastEmit.TryGetValue(id, out var last)) last = 0;
        if (now - last < ContagionProjectilesMod.Interval) return false;

        lastEmit[id] = now;

        // Live update values before emit
        var proj = __instance.carryProjectileModel.projectile;
        if (proj != null)
        {
            proj.pierce = ContagionProjectilesMod.Pierce;
            proj.GetDamageModel().damage = ContagionProjectilesMod.Damage;
            proj.GetBehavior<TravelStraitModel>().Speed = ContagionProjectilesMod.Speed;
        }
        if (__instance.carryProjectileModel.emission is ArcEmissionModel arc)
            arc.count = ContagionProjectilesMod.Count;

        return true;
    }
}


// Spread infection when ContagionProjectile hits a bloon
[HarmonyPatch(typeof(Projectile), nameof(Projectile.CollideBloon))]
static class InfectPatch
{
    static AddBehaviorToBloonModel.Mutator mutator;

    [HarmonyPostfix]
    static void Post(Projectile __instance, Bloon bloon, bool __result)
    {
        if (!__result || bloon == null) return;
        if (!ContagionProjectilesMod.Enabled) return;
        if (__instance?.projectileModel?.name != "ContagionProjectile") return;
        if (bloon.IsMutatedBy("ContagionInfection")) return;

        // Lazy init mutator
        if (mutator == null)
        {
            var gm = InGame.instance?.GetGameModel();
            var behavior = gm?.GetTower(TowerType.GlueGunner, 5, 0, 0)
                ?.GetWeapon()?.projectile?.GetBehavior<AddBehaviorToBloonModel>()?.Duplicate();
            if (behavior == null) return;

            var proj = gm.GetTower(TowerType.NinjaMonkey, 0, 0, 1).GetWeapon().projectile.Duplicate();
            proj.name = "ContagionProjectile";
            proj.RemoveBehaviors<AddBehaviorToBloonModel>();

            var carry = new CarryProjectileModel("ContagionCarry", proj,
                new ArcEmissionModel("Arc", 2, 0, 360f, null, true, false), default);

            behavior.mutationId = "ContagionInfection";
            behavior.lifespan = float.MaxValue;
            behavior.lifespanFrames = int.MaxValue;
            behavior.behaviors = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BloonBehaviorModel>(
                new BloonBehaviorModel[] { carry });

            mutator = new AddBehaviorToBloonModel.Mutator(
                behavior.behaviors, "ContagionInfection", behavior.overlayType,
                true, false, 0, 0, false, true);
        }

        bloon.AddMutator(mutator, -1);
    }
}
