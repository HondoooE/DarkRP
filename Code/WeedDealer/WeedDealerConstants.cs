namespace Sandbox;

public static class WeedDealerConstants
{
	public const string WeedWeaponPrefab = "weapons/weed/weed_bag.prefab";
	public const string WeedItemPrefab = "weapons/weed/item_weed_bag.prefab";
	public const string WeedPotPrefab = "entities/weed_dealer/weed_pot.prefab";
	public const string WeedBuyerPrefab = "entities/weed_dealer/weed_buyer.prefab";
	public const string WeedSeedShopId = "supplies/weed_seed";
	public const string WateringCanShopId = "supplies/watering_can";
	public const string WeedSeedModelPath = "models/rawcatalog/potatoes/potato1.vmdl";
	public const string WateringCanModelPath = "models/props/wateringcans/wateringcanmetallarge.vmdl";

	public const int WeedPotPurchasePrice = 300;
	public const int WeedSeedPurchasePrice = 80;
	public const int WateringCanPurchasePrice = 120;
	public const int WeedBuyerPurchasePrice = 500;
	public const int WeedNpcSellPrice = 300;
	public const int WeedHarvestYield = 1;

	public const float WeedWaterDeadlineSeconds = 45f;
	public const float WeedGrowthSeconds = 180f;
	public const float WeedHighDurationSeconds = 45f;
	public const float WeedHighHealAmount = 10f;
	public const float WeedHighMaxDurationSeconds = 270f;
	public const float WeedOverdoseDamage = 15f;
	public const float WeedLaughIntervalSeconds = 15f;

	public const string WeedDisplayName = "Weed Bag";
	public const string WeedLaughSoundPath = "sounds/weed/weed_laugh.sound";
	public const string WeedPlantSoundPath = "sounds/weed/weed_plant.sound";
	public const string WeedHarvestSoundPath = "sounds/weed/weed_harvest.sound";
}
