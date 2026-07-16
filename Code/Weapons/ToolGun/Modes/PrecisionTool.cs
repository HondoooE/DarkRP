[Icon( "gps_fixed" )]
[Title( "#tool.name.precision" )]
[ClassName( "precision" )]
[Group( "#tool.group.building" )]
public sealed class PrecisionTool : ToolMode
{
	[Property, Sync, Range( 0.01f, 64f ), Step( 0.01f )]
	public float PushPullAmount { get; set; } = 5f;

	[Sync] public bool PushPullAsPercent { get; set; } = false;
	[Sync] public bool RotateTarget { get; set; } = true;

	[Property, Sync, Range( 0.1f, 90f ), Step( 0.1f )]
	public float RotationSnapDegrees { get; set; } = 15f;

	[Sync] public bool FreezeTarget { get; set; } = true;

	SelectionPoint _source;
	float _rawRotation;
	float _snappedRotation;

	public override bool UseSnapGrid => true;
	public override bool AbsorbMouseInput => _source.IsValid() && Input.Down( "use" );
	public override string Description => _source.IsValid() ? "#tool.hint.precision.stage1" : "#tool.hint.precision.stage0";
	public override string PrimaryAction => _source.IsValid() ? "#tool.hint.precision.place" : "#tool.hint.precision.select";
	public override string SecondaryAction => "#tool.hint.precision.push";
	public override string ReloadAction => "#tool.hint.precision.pull";

	public override void OnControl()
	{
		base.OnControl();

		var select = TraceSelect();
		IsValidState = select.IsValid() && !select.IsWorld && !select.IsPlayer;

		if ( Input.Pressed( "reload" ) )
		{
			if ( IsValidState )
			{
				PushPull( select, PushPullAmount );
				ShootEffects( select );
			}

			return;
		}

		if ( _source.IsValid() )
		{
			UpdateRotationInput();

			if ( select.IsValid() )
				DrawPlacementPreview( GetPlacement( _source, GetSnappedSelectionPoint( select ), _snappedRotation ) );
		}

		if ( Input.Pressed( "attack2" ) && IsValidState )
		{
			PushPull( select, -PushPullAmount );
			ShootEffects( select );
			return;
		}

		if ( Input.Pressed( "attack1" ) )
		{
			if ( !_source.IsValid() )
			{
				if ( !IsValidState )
					return;

				_source = GetSnappedSelectionPoint( select );
				_rawRotation = 0f;
				_snappedRotation = 0f;
				ShootEffects( select );
				return;
			}

			if ( !select.IsValid() || select.GameObject == _source.GameObject )
				return;

			var target = GetSnappedSelectionPoint( select );
			Place( _source, target, _snappedRotation );
			ShootEffects( target );
			_source = default;
			_rawRotation = 0f;
			_snappedRotation = 0f;
		}
	}

	public override void OnCameraMove( Player player, ref Angles angles )
	{
		if ( AbsorbMouseInput )
			angles = default;

		base.OnCameraMove( player, ref angles );
	}

	void UpdateRotationInput()
	{
		if ( !_source.IsValid() || !Input.Down( "use" ) )
			return;

		var delta = Input.AnalogLook.yaw;
		_rawRotation += delta;

		var snap = MathF.Max( 1f, RotationSnapDegrees );
		_snappedRotation = MathF.Round( _rawRotation / snap ) * snap;
		Toolgun.UpdateJoystick( new Angles( delta, 0, 0 ) );
	}

	SelectionPoint GetSnappedSelectionPoint( SelectionPoint select )
	{
		if ( !select.IsValid() || SnapGrid is null || !Input.Down( "use" ) )
			return select;

		if ( _source.IsValid() )
			return select;

		var snappedLocalPos = select.GameObject.WorldTransform.ToLocal( new Transform( SnapGrid.LastSnapWorldPos ) ).Position;
		var local = select.LocalTransform;
		local.Position = snappedLocalPos;
		select.LocalTransform = local;
		return select;
	}

	Transform GetPlacement( SelectionPoint source, SelectionPoint target, float rotationOffset )
	{
		var moving = source.GameObject.Network.RootGameObject ?? source.GameObject;
		var targetTx = target.WorldTransform();
		var placementRotation = RotateTarget
			? GetSurfaceAlignedRotation( moving, source, targetTx )
			: moving.WorldRotation;

		var sourceLocalPosition = moving.WorldTransform.ToLocal( new Transform( source.WorldPosition() ) ).Position;
		var placement = new Transform();
		placement.Rotation = placementRotation;
		placement.Position = target.WorldPosition() + placement.Rotation * -sourceLocalPosition * moving.WorldScale;
		placement.Scale = moving.WorldScale;

		if ( MathF.Abs( rotationOffset ) > 0.001f )
		{
			var contactPoint = target.WorldPosition();
			var axisRotation = Rotation.FromAxis( -targetTx.Rotation.Forward, rotationOffset );
			placement.Position = contactPoint + axisRotation * (placement.Position - contactPoint);
			placement.Rotation = axisRotation * placement.Rotation;
		}

		placement.Position += GetSurfaceCorrection( moving, placement, target.WorldPosition(), targetTx.Rotation.Forward.Normal );
		return placement;
	}

	Rotation GetSurfaceAlignedRotation( GameObject moving, SelectionPoint source, Transform targetTx )
	{
		var sourceNormal = source.WorldTransform().Rotation.Forward.Normal;
		var targetNormal = -targetTx.Rotation.Forward.Normal;

		var from = Rotation.LookAt( sourceNormal, GetStableUp( moving.WorldRotation.Up, sourceNormal ) );
		var to = Rotation.LookAt( targetNormal, GetStableUp( moving.WorldRotation.Up, targetNormal ) );

		return to * from.Inverse * moving.WorldRotation;
	}

	static Vector3 GetStableUp( Vector3 preferredUp, Vector3 forward )
	{
		var up = preferredUp - forward * Vector3.Dot( preferredUp, forward );

		if ( up.LengthSquared < 0.001f )
			up = Vector3.Up - forward * Vector3.Dot( Vector3.Up, forward );

		if ( up.LengthSquared < 0.001f )
			up = Vector3.Right - forward * Vector3.Dot( Vector3.Right, forward );

		return up.Normal;
	}

	float GetSurfaceCorrection( GameObject moving, Transform placement, Vector3 planePoint, Vector3 planeNormal )
	{
		var worldBounds = DuplicationData.GetWorldBounds( moving );
		var localBounds = WorldBoundsToLocal( worldBounds, moving.WorldTransform );
		var minDistance = float.MaxValue;

		foreach ( var corner in GetCorners( localBounds ) )
		{
			var world = placement.PointToWorld( corner );
			minDistance = MathF.Min( minDistance, Vector3.Dot( world - planePoint, planeNormal ) );
		}

		return minDistance < 0f ? -minDistance : 0f;
	}

	void DrawPlacementPreview( Transform placement )
	{
		var root = _source.GameObject.Network.RootGameObject ?? _source.GameObject;
		var builder = new LinkedGameObjectBuilder();
		builder.AddConnected( root );

		foreach ( var obj in builder.Objects )
		{
			var previewTransform = obj == root
				? placement
				: placement.ToWorld( root.WorldTransform.ToLocal( obj.WorldTransform ) );

			DebugOverlay.GameObject( obj, transform: previewTransform, color: Color.White.WithAlpha( 0.3f ) );
		}
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void PushPull( SelectionPoint point, float amount )
	{
		if ( !CanUseToolOn( point ) )
			return;

		if ( !TryUseToolActionCooldown() )
			return;

		var normal = point.WorldTransform().Rotation.Forward.Normal;
		var root = point.GameObject.Network.RootGameObject ?? point.GameObject;
		var distance = GetMoveDistance( root, amount );
		MoveContraption( root, new Transform( root.WorldPosition + normal * distance, root.WorldRotation, root.WorldScale ) );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Place( SelectionPoint source, SelectionPoint target, float rotationOffset )
	{
		if ( !CanUseToolOn( source ) || !CanUseToolOn( target ) )
			return;

		if ( source.GameObject == target.GameObject )
			return;

		if ( !TryUseToolActionCooldown() )
			return;

		var root = source.GameObject.Network.RootGameObject ?? source.GameObject;
		MoveContraption( root, GetPlacement( source, target, rotationOffset ) );
	}

	void MoveContraption( GameObject root, Transform destination )
	{
		var builder = new LinkedGameObjectBuilder();
		builder.AddConnected( root );

		var oldRoot = root.WorldTransform;
		foreach ( var obj in builder.Objects )
		{
			var relative = oldRoot.ToLocal( obj.WorldTransform );
			obj.WorldTransform = obj == root ? destination : destination.ToWorld( relative );

			if ( FreezeTarget )
			{
				foreach ( var rb in obj.GetComponentsInChildren<Rigidbody>( true ) )
					rb.MotionEnabled = false;
			}
		}
	}

	float GetMoveDistance( GameObject root, float amount )
	{
		if ( !PushPullAsPercent )
			return amount;

		var bounds = DuplicationData.GetWorldBounds( root );
		var depth = MathF.Max( 1f, bounds.Size.Length );
		return depth * (amount / 100f);
	}

	static BBox WorldBoundsToLocal( BBox bounds, Transform localSpace )
	{
		var initialized = false;
		var result = default( BBox );

		foreach ( var corner in GetCorners( bounds ) )
		{
			var local = localSpace.ToLocal( new Transform( corner ) ).Position;
			var pointBox = BBox.FromPositionAndSize( local, 0.01f );
			result = initialized ? result.AddBBox( pointBox ) : pointBox;
			initialized = true;
		}

		return result;
	}

	static IEnumerable<Vector3> GetCorners( BBox bounds )
	{
		var mins = bounds.Mins;
		var maxs = bounds.Maxs;

		yield return new Vector3( mins.x, mins.y, mins.z );
		yield return new Vector3( mins.x, mins.y, maxs.z );
		yield return new Vector3( mins.x, maxs.y, mins.z );
		yield return new Vector3( mins.x, maxs.y, maxs.z );
		yield return new Vector3( maxs.x, mins.y, mins.z );
		yield return new Vector3( maxs.x, mins.y, maxs.z );
		yield return new Vector3( maxs.x, maxs.y, mins.z );
		yield return new Vector3( maxs.x, maxs.y, maxs.z );
	}
}
