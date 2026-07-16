using Sandbox;
using Sandbox.UI;

public sealed class WeedBagCarryable : BaseCarryable
{
	[Sync( SyncFlags.FromHost )] public int StackCount { get; set; } = 1;
	public int MaxStackSize => 30;
	private bool wasMenuOpen;

	public int AddToStack( int amount )
	{
		if ( !Networking.IsHost )
			return 0;

		var added = Math.Max( 0, amount );
		if ( added <= 0 )
			return 0;

		var space = MaxStackSize - StackCount;
		if ( space <= 0 )
			return 0;

		added = Math.Min( added, space );
		StackCount += added;
		UpdateDisplayState();
		return added;
	}

	public override void OnAdded( Player player )
	{
		UpdateDisplayState();
	}

	public override void OnControl( Player player )
	{
		var menuOpen = Chat.IsOpenLocally || ReportMenu.IsOpenLocally || Tablet.IsOpenLocally || WeedDealerMenu.IsOpen;

		if ( menuOpen )
		{
			wasMenuOpen = true;
			return;
		}

		// Skip the frame a menu just closed to prevent the closing click from consuming weed
		if ( wasMenuOpen )
		{
			wasMenuOpen = false;
			return;
		}

		if ( Input.Pressed( "attack1" ) )
		{
			RequestConsumeOne();
		}
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		UpdateDisplayState();
	}

	public int RemoveUnits( int amount )
	{
		if ( !Networking.IsHost )
			return 0;

		var removed = Math.Min( Math.Max( amount, 0 ), StackCount );
		if ( removed <= 0 )
			return 0;

		StackCount -= removed;
		UpdateDisplayState();

		if ( StackCount <= 0 )
		{
			var inventory = Owner?.GetComponent<PlayerInventory>();
			var wasActive = inventory?.ActiveWeapon == this;

			GameObject.Destroy();

			if ( wasActive && inventory.IsValid() )
			{
				inventory.SwitchWeapon( inventory.GetBestWeapon() );
			}
		}

		return removed;
	}

	private void UpdateDisplayState()
	{
		var safeCount = Math.Max( 1, StackCount );
		DisplayName = safeCount > 1
			? $"{WeedDealerConstants.WeedDisplayName} x{safeCount}"
			: WeedDealerConstants.WeedDisplayName;
	}

	[Rpc.Host]
	private void RequestConsumeOne()
	{
		if ( !Owner.IsValid() || Rpc.Caller != Owner.Network.Owner )
			return;

		// Capture owner reference before RemoveUnits (which may destroy the weapon on last unit)
		var owner = Owner;
		var callerConnection = Rpc.Caller;

		if ( RemoveUnits( 1 ) <= 0 )
			return;

		if ( owner.IsValid() )
		{
			owner.ApplyWeedHigh( WeedDealerConstants.WeedHighDurationSeconds, WeedDealerConstants.WeedHighHealAmount );
			BroadcastConsumeEffects( owner.Id );

			using ( Rpc.FilterInclude( callerConnection ) )
			{
				SendConsumeNotice();
			}
		}
	}

	[Rpc.Broadcast]
	private static void BroadcastConsumeEffects( Guid playerId )
	{
		var player = Game.ActiveScene?.GetAllComponents<Player>()
			.FirstOrDefault( p => p.GameObject.Id == playerId );

		if ( player.IsValid() && player.Controller.IsValid() && player.Controller.Renderer.IsValid() )
		{
			player.Controller.Renderer.Set( "b_attack", true );
		}
	}

	[Rpc.Broadcast]
	private static void SendConsumeNotice()
	{
		Sandbox.UI.Notices.AddNotice( "You consumed weed. Healing over time...", 3 );
	}
}
