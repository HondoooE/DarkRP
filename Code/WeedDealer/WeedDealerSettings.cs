namespace Sandbox;

/// <summary>
/// Server ConVars for the weed dealer dynamic-pricing market.
/// Price drifts down with each sale and recovers toward the base over time.
/// </summary>
public static class WeedDealerSettings
{
	// Target full-farm income: $50k+/hr. Math at default values:
	//   1 pot per 180s cycle: 3 × $150 - $80 plant = $370 net = $2.06/sec/pot = ~$7,400/hr/pot
	//   7-pot farm (modest large grow): ~$51k/hr
	//   12-pot farm (full): ~$88k/hr before saturation drag
	// Saturation pulls actual sustained rate down ~15-25% but full-farm dealers still
	// hit $50k+/hr easily.

	[ConVar( "sb.weed.price.base", ConVarFlags.Saved )]
	public static float BasePrice { get; set; } = 300f;

	[ConVar( "sb.weed.price.min", ConVarFlags.Saved )]
	public static float MinPrice { get; set; } = 250f;

	[ConVar( "sb.weed.price.max", ConVarFlags.Saved )]
	public static float MaxPrice { get; set; } = 350f;

	// Per-bag drop on sale. Light pressure so multi-pot farms don't bottom out instantly.
	[ConVar( "sb.weed.price.dropperbag", ConVarFlags.Saved )]
	public static float DropPerBag { get; set; } = 2f;

	// Price recovery per second while no sales happen. Recovers toward BasePrice.
	// Fast recovery so a high-volume farm sees the price climb back between rounds of sales.
	[ConVar( "sb.weed.price.recoverypersecond", ConVarFlags.Saved )]
	public static float RecoveryPerSecond { get; set; } = 1.0f;

	// Periodic random market jitter. Every PeriodSeconds the BasePrice nudges by
	// ±PeriodJitterPercent so sustained inactivity still produces movement.
	[ConVar( "sb.weed.price.periodseconds", ConVarFlags.Saved )]
	public static float PeriodSeconds { get; set; } = 300f;

	[ConVar( "sb.weed.price.periodjitterpercent", ConVarFlags.Saved )]
	public static float PeriodJitterPercent { get; set; } = 0.15f;
}
