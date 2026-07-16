using Sandbox.Rendering;
using VeloX;

public sealed class SpeedgunWeapon : BaseCarryable
{
	const float TraceRange = 5000f;
	const float InchesPerSecondToKmh = 0.09144f;

	public override void DrawHud( HudPainter painter, Vector2 crosshair )
	{
		var trace = Scene.Trace.Ray( AimRay, TraceRange )
			.IgnoreGameObjectHierarchy( AimIgnoreRoot )
			.WithoutTags( "playercontroller", "player" )
			.UseHitboxes()
			.Run();

		var speedKmh = GetTargetSpeedKmh( trace.GameObject );
		var hasReading = speedKmh.HasValue;
		var textValue = hasReading ? $"{MathF.Round( speedKmh.Value )} km/t" : "-- km/t";
		var color = hasReading ? Color.White : Color.White.WithAlpha( 0.55f );

		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawCircle( crosshair, 9f, Color.Black.WithAlpha( 0.7f ) );
		painter.DrawCircle( crosshair, 5f, hasReading ? Color.Green : Color.Red );

		var text = new TextRendering.Scope( textValue, color, 28 )
		{
			FontName = "Poppins",
			FontWeight = 700
		};

		painter.DrawText( text, new Rect( crosshair.x - 90f, crosshair.y + 20f, 180f, 34f ), TextFlag.Center );
	}

	static float? GetTargetSpeedKmh( GameObject target )
	{
		if ( !target.IsValid() )
			return null;

		var vehicle = target.Components.Get<VehicleController>( FindMode.EverythingInSelfAndAncestors );
		if ( vehicle.IsValid() )
			return vehicle.TotalSpeed * InchesPerSecondToKmh;

		var body = target.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
		if ( body.IsValid() )
			return body.Velocity.Length * InchesPerSecondToKmh;

		return null;
	}
}
