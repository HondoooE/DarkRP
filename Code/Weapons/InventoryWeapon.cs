using Sandbox.Rendering;

public sealed class InventoryWeapon : BaseCarryable
{
	const float PickupRange = 170f;

	public override void OnControl( Player player )
	{
		if ( !player.IsValid() || !player.GameObject.IsValid() )
			return;

		if ( Input.Pressed( "attack1" ) )
			TryPocketLookedObject();

		if ( Input.Pressed( "attack2" ) )
			RequestQuickSpawn();

		if ( Input.Pressed( "reload" ) )
			RoleplayInventoryPanel.Open();
	}

	void TryPocketLookedObject()
	{
		var traceBuilder = Scene.Trace.Ray( AimRay, PickupRange )
			.IgnoreGameObjectHierarchy( AimIgnoreRoot )
			.WithoutTags( "playercontroller", "player" )
			.UseHitboxes();

		var trace = traceBuilder.Run();
		if ( !trace.GameObject.IsValid() )
			trace = traceBuilder.Radius( 14f ).Run();

		if ( !trace.GameObject.IsValid() )
		{
			RequestPocketLook( Guid.Empty );
			return;
		}

		RequestPocketLook( trace.GameObject.Id );
	}

	public override void DrawHud( HudPainter painter, Vector2 crosshair )
	{
		painter.SetBlendMode( BlendMode.Lighten );
		painter.DrawCircle( crosshair, 6f, Color.White );
	}

	[Rpc.Host]
	void RequestPocketLook( Guid targetId )
	{
		if ( Rpc.Caller != Owner?.Network.Owner )
			return;

		var inventory = EnsureInventory();
		if ( !inventory.IsValid() )
			return;

		if ( targetId == Guid.Empty )
			inventory.RequestPocketLook();
		else
			inventory.RequestPocketTarget( targetId );
	}

	[Rpc.Host]
	void RequestQuickSpawn()
	{
		if ( Rpc.Caller != Owner?.Network.Owner )
			return;

		var inventory = EnsureInventory();
		if ( !inventory.IsValid() )
			return;

		inventory.RequestQuickSpawn();
	}

	RoleplayInventory EnsureInventory()
	{
		var owner = Owner;
		if ( !owner.IsValid() )
			return null;

		var inventory = owner.GetComponent<RoleplayInventory>();
		if ( inventory.IsValid() )
			return inventory;

		return owner.GameObject.AddComponent<RoleplayInventory>();
	}
}
