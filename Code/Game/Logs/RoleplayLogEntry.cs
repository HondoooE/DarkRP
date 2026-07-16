public sealed class RoleplayLogEntry
{
	public long Id { get; set; }
	public long UnixTime { get; set; }
	public string CategoryId { get; set; }
	public string CategoryName { get; set; }
	public string ActorName { get; set; }
	public long ActorSteamId { get; set; }
	public string ActorJob { get; set; }
	public string TargetName { get; set; }
	public long TargetSteamId { get; set; }
	public string TargetJob { get; set; }
	public string Action { get; set; }
	public string Reason { get; set; }
	public string Weapon { get; set; }
	public string Summary { get; set; }
	public List<RoleplayLogDetail> Details { get; set; } = [];
}

public sealed class RoleplayLogDetail
{
	public string Label { get; set; }
	public string Value { get; set; }

	public RoleplayLogDetail()
	{
	}

	public RoleplayLogDetail( string label, string value )
	{
		Label = label;
		Value = value;
	}
}
