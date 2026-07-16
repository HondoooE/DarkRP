using Sandbox;
using System;
using System.Collections.Generic;

namespace VeloX;

/// <summary>
/// Aerodynamics model: applies longitudinal and lateral drag proportional to
/// v² using real-world Cd values (frontal + side areas calculated from
/// <see cref="VeloXBase.Dimensions"/>). Also applies configurable downforce
/// points that scale quadratically with speed up to <see cref="MaxDownforceSpeed"/>.
/// </summary>
public partial class VeloXCar
{

	private class DownforcePoint
	{
		[KeyProperty] public float MaxForce { get; set; }
		[KeyProperty] public Vector3 Position { get; set; }
	}
	public const float RHO = 1.225f;

	[Feature( "Aerodinamics" ), Button( "Set by bounds" )]
	internal void SetDimensionsByBounds()
	{
		Dimensions = GameObject.GetBounds().Size * 0.0254f;
	}

	[Property, Feature( "Aerodinamics" )] public float FrontalCd { get; set; } = 0.35f;
	[Property, Feature( "Aerodinamics" )] public float SideCd { get; set; } = 1.05f;
	[Property, Feature( "Aerodinamics" )] public float MaxDownforceSpeed { get; set; } = 80f;
	[Property, Feature( "Aerodinamics" )] private List<DownforcePoint> DownforcePoints { get; set; } = [];

	private float _forwardSpeed;
	private float _frontalArea;

	private float _sideArea;
	private float _sideSpeed;
	private float lateralDragForce;
	private float longitudinalDragForce;

	private void SimulateAerodinamics( float dt )
	{
		if ( TotalSpeed < 1f )
		{
			longitudinalDragForce = 0;
			lateralDragForce = 0;
			return;
		}

		_frontalArea = Dimensions.y * Dimensions.z;
		_sideArea = Dimensions.x * Dimensions.z;
		_forwardSpeed = LocalVelocity.x.InchToMeter();
		_sideSpeed = LocalVelocity.y.InchToMeter();

		longitudinalDragForce = 2 * RHO * _frontalArea * FrontalCd * MathF.Pow( _forwardSpeed * _forwardSpeed, 0.95f ) * (_forwardSpeed > 0 ? -1f : 1f);
		lateralDragForce = 2 * RHO * _sideArea * SideCd * (_sideSpeed * _sideSpeed) * (_sideSpeed > 0 ? -1f : 1f);
		var force = new Vector3( longitudinalDragForce.MeterToInch(), lateralDragForce.MeterToInch(), 0 ).RotateAround( Vector3.Zero, WorldRotation );
		Body.ApplyForce( force );

		float speedPercent = TotalSpeed / MaxDownforceSpeed;
		float forceCoeff = 1f - (1f - MathF.Pow( speedPercent, 2f ));

		for ( int i = 0; i < DownforcePoints.Count; i++ )
		{
			var dp = DownforcePoints[i];
			Body.ApplyForceAt( Transform.World.PointToWorld( dp.Position ), forceCoeff.MeterToInch() * dp.MaxForce.MeterToInch() * -WorldRotation.Up );
		}
	}

	protected override void DrawGizmos()
	{
		// Convert Dimensions from metres to inches for correct gizmo scale
		var size = new Vector3(
			Dimensions.x.MeterToInch(),
			Dimensions.y.MeterToInch(),
			Dimensions.z.MeterToInch() );
		var half = size * 0.5f;

		DrawAeroBox( half );

		if ( !Gizmo.IsSelected )
			return;

		Gizmo.Draw.IgnoreDepth = true;

		DrawFrontalSection( half );
		DrawSideSection( half );
		DrawWindIndicator( half );
		DrawDownforceGizmos();
	}

	/// <summary>Wireframe + translucent fill showing the aerodynamic reference volume.</summary>
	private void DrawAeroBox( Vector3 half )
	{
		var box = BBox.FromPositionAndSize( 0, half * 2f );

		Gizmo.Draw.Color = new Color( 0.35f, 0.7f, 1f, 0.03f );
		Gizmo.Draw.SolidBox( box );

		Gizmo.Draw.Color = new Color( 0.35f, 0.7f, 1f, 0.12f );
		Gizmo.Draw.LineThickness = 0.25f;
		Gizmo.Draw.LineBBox( box );
	}

	/// <summary>Frontal cross-section (YZ plane at +X) — visualises longitudinal drag area.</summary>
	private void DrawFrontalSection( Vector3 half )
	{
		float x = half.x;

		// Translucent fill
		Gizmo.Draw.Color = new Color( 1f, 0.25f, 0.15f, 0.06f );
		Gizmo.Draw.SolidBox( new BBox(
			new Vector3( x - 0.05f, -half.y, -half.z ),
			new Vector3( x + 0.05f, half.y, half.z ) ) );

		// Outline
		Gizmo.Draw.Color = new Color( 1f, 0.35f, 0.2f, 0.6f );
		Gizmo.Draw.LineThickness = 0.5f;
		var a = new Vector3( x, -half.y, -half.z );
		var b = new Vector3( x, half.y, -half.z );
		var c = new Vector3( x, half.y, half.z );
		var d = new Vector3( x, -half.y, half.z );
		Gizmo.Draw.Line( a, b );
		Gizmo.Draw.Line( b, c );
		Gizmo.Draw.Line( c, d );
		Gizmo.Draw.Line( d, a );

		// Cross hatching
		Gizmo.Draw.Color = new Color( 1f, 0.35f, 0.2f, 0.15f );
		Gizmo.Draw.LineThickness = 0.25f;
		Gizmo.Draw.Line( a, c );
		Gizmo.Draw.Line( b, d );

		// Label
		float area = Dimensions.y * Dimensions.z;
		Gizmo.Draw.Color = new Color( 1f, 0.45f, 0.3f );
		Gizmo.Draw.Text( $"Front  Cd {FrontalCd:F2}  {area:F2} m²",
			new Transform( new Vector3( x + 2f, 0, half.z + 4f ) ), size: 12 );
	}

	/// <summary>Side cross-section (XZ plane at +Y) — visualises lateral drag area.</summary>
	private void DrawSideSection( Vector3 half )
	{
		float y = half.y;

		// Translucent fill
		Gizmo.Draw.Color = new Color( 0.15f, 0.4f, 1f, 0.06f );
		Gizmo.Draw.SolidBox( new BBox(
			new Vector3( -half.x, y - 0.05f, -half.z ),
			new Vector3( half.x, y + 0.05f, half.z ) ) );

		// Outline
		Gizmo.Draw.Color = new Color( 0.25f, 0.5f, 1f, 0.6f );
		Gizmo.Draw.LineThickness = 0.5f;
		var a = new Vector3( -half.x, y, -half.z );
		var b = new Vector3( half.x, y, -half.z );
		var c = new Vector3( half.x, y, half.z );
		var d = new Vector3( -half.x, y, half.z );
		Gizmo.Draw.Line( a, b );
		Gizmo.Draw.Line( b, c );
		Gizmo.Draw.Line( c, d );
		Gizmo.Draw.Line( d, a );

		// Cross hatching
		Gizmo.Draw.Color = new Color( 0.25f, 0.5f, 1f, 0.15f );
		Gizmo.Draw.LineThickness = 0.25f;
		Gizmo.Draw.Line( a, c );
		Gizmo.Draw.Line( b, d );

		// Label
		float area = Dimensions.x * Dimensions.z;
		Gizmo.Draw.Color = new Color( 0.35f, 0.6f, 1f );
		Gizmo.Draw.Text( $"Side  Cd {SideCd:F2}  {area:F2} m²",
			new Transform( new Vector3( 0, y + 2f, half.z + 4f ) ), size: 12 );
	}

	/// <summary>Arrow indicating the oncoming wind direction at the front.</summary>
	private void DrawWindIndicator( Vector3 half )
	{
		float startX = half.x + 20f;
		float endX = half.x + 4f;
		float z = half.z * 0.5f;

		Gizmo.Draw.Color = new Color( 0.5f, 0.85f, 1f, 0.5f );
		Gizmo.Draw.LineThickness = 0.5f;
		Gizmo.Draw.Arrow( new Vector3( startX, 0, z ), new Vector3( endX, 0, z ), 4f );

		// Parallel guide lines for airflow
		Gizmo.Draw.Color = new Color( 0.5f, 0.85f, 1f, 0.15f );
		Gizmo.Draw.LineThickness = 0.25f;
		for ( int i = -1; i <= 1; i += 2 )
		{
			float yOff = half.y * 0.4f * i;
			Gizmo.Draw.Line(
				new Vector3( startX, yOff, z ),
				new Vector3( endX + 2f, yOff * 0.8f, z ) );
		}
	}

	/// <summary>Per-point downforce markers with force arrows and labels.</summary>
	private void DrawDownforceGizmos()
	{
		if ( DownforcePoints is null || DownforcePoints.Count == 0 )
			return;

		float peak = 1f;
		foreach ( var dp in DownforcePoints )
			peak = MathF.Max( peak, MathF.Abs( dp.MaxForce ) );

		for ( int i = 0; i < DownforcePoints.Count; i++ )
		{
			var dp = DownforcePoints[i];
			var pos = dp.Position;
			float t = MathF.Abs( dp.MaxForce ) / peak;

			// Cyan (low force) → orange-red (high force)
			var col = Color.Lerp( new Color( 0.2f, 0.85f, 1f ), new Color( 1f, 0.35f, 0.1f ), t );

			// Ring at the application point
			Gizmo.Draw.Color = col.WithAlpha( 0.7f );
			Gizmo.Draw.LineThickness = 0.5f;
			float ring = 1.5f + t * 2f;
			DrawHorizontalCircle( pos, ring, 20 );

			// Downward force arrow
			float len = 6f + t * 18f;
			var tip = pos + Vector3.Down * len;
			Gizmo.Draw.Color = col;
			Gizmo.Draw.LineThickness = 0.5f;
			Gizmo.Draw.Arrow( pos, tip, len * 0.18f );

			// Ground-impact ring
			Gizmo.Draw.Color = col.WithAlpha( 0.2f );
			Gizmo.Draw.LineThickness = 0.25f;
			DrawHorizontalCircle( tip, ring * 1.8f, 20 );

			// Force label
			Gizmo.Draw.Color = col;
			Gizmo.Draw.Text( $"{dp.MaxForce:F0} N",
				new Transform( pos + Vector3.Up * 4f ), size: 14 );

			// Connection line to the next point
			if ( i < DownforcePoints.Count - 1 )
			{
				Gizmo.Draw.Color = new Color( 1f, 0.85f, 0.3f, 0.12f );
				Gizmo.Draw.LineThickness = 0.25f;
				Gizmo.Draw.Line( pos, DownforcePoints[i + 1].Position );
			}
		}
	}

	/// <summary>Draws a flat circle in the horizontal (XY) plane.</summary>
	private static void DrawHorizontalCircle( Vector3 center, float radius, int segments )
	{
		for ( int i = 0; i < segments; i++ )
		{
			float a0 = i / (float)segments * 360f;
			float a1 = (i + 1) / (float)segments * 360f;
			var p0 = center + Vector3.Forward.RotateAround( Vector3.Zero, new Angles( 0, a0, 0 ) ) * radius;
			var p1 = center + Vector3.Forward.RotateAround( Vector3.Zero, new Angles( 0, a1, 0 ) ) * radius;
			Gizmo.Draw.Line( p0, p1 );
		}
	}
}
