using System.Collections.Generic;

namespace VeloX;

[AssetType( Name = "Engine", Extension = "engine", Category = "VeloX" )]
[Icon( "local_fire_department" )]
public sealed class EngineResource : GameResource
{
	[Property] public string Name { get; set; } = "Engine";

	/// <summary>
	///     Price of the engine.
	/// </summary>
	[Property] public int Price { get; set; }

	/// <summary>
	///     Shop category of the engine.
	/// </summary>
	[Property] public PartCategory Category { get; set; } = PartCategory.Standard;

	/// <summary>
	///     Engine type. ICE or Electric.
	/// </summary>
	[Property] public Engine.EngineType Type { get; set; } = Engine.EngineType.ICE;

	/// <summary>
	///     Maximum engine power in HP.
	/// </summary>
	[Property, Group( "Power" )] public float MaxPower { get; set; } = 160;

	/// <summary>
	///     Power curve. X = RPM percent [0,1], Y = power coefficient [0,1].
	/// </summary>
	[Property, Group( "Power" )] public Curve PowerCurve { get; set; } = new( new List<Curve.Frame>() { new( 0, 0.4f ), new( 0.16f, 0.65f ), new( 0.32f, 0.85f ), new( 0.64f, 1f ), new( 0.8f, 0.9f ), new( 0.9f, 0.6f ), new( 1f, 0.2f ) } );

	/// <summary>
	///     Engine loss percent (pumping, friction). 0 to 1.
	/// </summary>
	[Property, Group( "Power" ), Range( 0, 1 )] public float EngineLossPercent { get; set; } = 0.15f;

	/// <summary>
	///     RPM at which idler circuit keeps the engine when there is no input.
	/// </summary>
	[Property, Group( "RPM" )] public float IdleRPM { get; set; } = 900;

	/// <summary>
	///     Engine RPM at which rev limiter activates.
	/// </summary>
	[Property, Group( "RPM" )] public float RevLimiterRPM { get; set; } = 6700;

	/// <summary>
	///     Duration of rev limiter fuel cutoff.
	/// </summary>
	[Property, Group( "RPM" )] public float RevLimiterCutoffDuration { get; set; } = 0.12f;

	/// <summary>
	///     Angular inertia of the engine.
	/// </summary>
	[Property, Range( 0.0002f, 2f )] public float Inertia { get; set; } = 0.05f;

	/// <summary>
	///     Auto-start engine on throttle input.
	/// </summary>
	[Property] public bool AutoStartOnThrottle { get; set; } = true;

	/// <summary>
	///     Start engine immediately without running the starter.
	/// </summary>
	[Property] public bool FlyingStartEnabled { get; set; }

	/// <summary>
	///     Duration of starter motor operation.
	/// </summary>
	[Property] public float StartDuration { get; set; } = 0.5f;

	/// <summary>
	///     Engine sound stream resource.
	/// </summary>
	[Property] public EngineStream Stream { get; set; }

	public static IReadOnlyList<EngineResource> All => ResourceLibrary.GetAll<EngineResource>().ToList();

	/// <summary>
	///     Applies this resource data to an Engine component.
	/// </summary>
	public void ApplyTo( Engine engine )
	{
		engine.ApplyResource( this );
	}
}
