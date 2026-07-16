namespace Sandbox;

public sealed class RoleplayInventoryEntry
{
	public string ItemId { get; set; }
	public string DisplayName { get; set; }
	public int Amount { get; set; }
	public string SpawnPrefabPath { get; set; }
	public string SpawnModelPath { get; set; }
	public bool CanSpawn { get; set; } = true;
	public bool CanUse { get; set; }
	public bool CanQuickSpawn { get; set; } = true;
}
