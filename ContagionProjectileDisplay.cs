using BTD_Mod_Helper.Api.Display;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Models.Towers;
using Il2CppAssets.Scripts.Unity;
using Il2CppAssets.Scripts.Unity.Display;

namespace ContagionProjectiles;

public class ContagionProjectileDisplay : ModDisplay
{
    // Use Glue Gunner 3-0-0 projectile for glue blob visual
    public override string BaseDisplay =>
        Game.instance.model.GetTower(TowerType.GlueGunner, 5, 0, 0).GetWeapon().projectile.display.guidRef;

    public override void ModifyDisplayNode(UnityDisplayNode node)
    {
        // Tint it green/toxic looking
        foreach (var renderer in node.GetMeshRenderers())
        {
            renderer.AdjustHSV(90f, 0.5f, 0.1f);  // Green-ish toxic tint
        }
    }
}
