public sealed class DroppedWeapon : Component, Component.IPressable, PlayerController.IEvents
{
	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var weapon = GetComponent<BaseCarryable>();
		if ( !weapon.IsValid() ) return null;

		var name = weapon.DisplayName.ToUpper();

		if ( HasInput() ) return new IPressable.Tooltip( "Can't pick this up", "block", name );
		return new IPressable.Tooltip( "Pick up", "inventory_2", name );
	}

	private bool HasInput()
	{
		var weapon = GetComponent<BaseWeapon>();
		if ( !weapon.IsValid() ) return false;
		return weapon.ShootInput.IsEnabled || weapon.SecondaryInput.IsEnabled;
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		//
		// Can't pick up weapons that are fireable by a contraption
		//
		if ( HasInput() ) return false;

		return CanPlayerInteract( e );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		if ( !CanPlayerInteract( e ) )
			return false;

		DoPickup( e.Source.GameObject );
		return true;
	}

	private bool CanPlayerInteract( IPressable.Event e )
	{
		var player = e.Source.IsValid() ? e.Source.GameObject.Root.GetComponent<Player>() : null;
		return player.IsValid() && player.CanInteractWithPressable( this );
	}

	[Rpc.Host]
	private void DoPickup( GameObject presserObject )
	{
		if ( !presserObject.IsValid() ) return;

		var player = presserObject.Root.GetComponent<Player>();
		if ( !player.IsValid() ) return;

		var inventory = player.GetComponent<PlayerInventory>();
		if ( !inventory.IsValid() ) return;

		TakeIntoInventory( inventory );
	}

	/// <summary>
	/// Disables world-physics components and moves the weapon into the player's inventory.
	/// </summary>
	private void TakeIntoInventory( PlayerInventory inventory )
	{
		var weapon = GetComponent<BaseCarryable>();
		if ( !weapon.IsValid() ) return;

		// seems to fix missing audio on shipment weapons
		var prefabSource = weapon.GameObject.PrefabInstanceSource;
		if ( !string.IsNullOrWhiteSpace( prefabSource ) && inventory.Pickup( prefabSource ) )
		{
			weapon.DestroyGameObject();
			return;
		}

		Enabled = false;

		inventory.Take( weapon, true );
	}
}
