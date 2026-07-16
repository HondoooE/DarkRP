using Sandbox.Citizen;
using Sandbox.UI;

namespace Sandbox;

/// <summary>
/// Job-issued pickaxe for the Miner job. Click attack1 to swing — each click is
/// one hit on the looked-at <see cref="MiningOreNode"/> within range. The fourth
/// hit (default <c>HitsPerOre</c>) breaks the rock and drops a <see cref="MaterialPickup"/>
/// the player presses E to collect.
///
/// Detection uses proximity + look cone (NOT raycast). No hold-progress bar —
/// the per-hit audio + the visible hit count on the node billboard are the
/// feedback. Visual swing animation is driven by the citizen anim graph
/// (<c>holdtype_attack</c> / <c>b_attack</c>) + ViewModel.OnAttack(), same
/// pattern as <see cref="BatonWeapon"/>.
///
/// Viewmodel uses the Half-Life crowbar arms (<c>v_crowbar.vmdl</c>) so the
/// player sees animated hands holding the pickaxe in first person. The pickaxe
/// model is authored as a child of the <c>hold_R</c> bone inside
/// <c>pickaxe_vm.prefab</c> — bones drive its position during the swing anim.
/// </summary>
public sealed class PickaxeWeapon : BaseCarryable
{
	private RealTimeSince timeSinceLastSwing = 100f;

	/// <summary>
	/// Min seconds between swings. Prevents click-spam autoclickers from
	/// breaking rocks instantly + paces the per-hit audio so the staged
	/// hit_1/hit_2/hit_3 clips don't overlap.
	/// </summary>
	private const float SwingCooldown = 0.6f;

	private const float LookConeDot = 0.92f;

	public PickaxeWeapon()
	{
		// Citizen anim graph hold pose. The graph's holdtype_attack + b_attack
		// params drive the swing animation when SwingEffects fires.
		HoldType = CitizenAnimationHelper.HoldTypes.Swing;
	}

	public override IReadOnlyList<(string Action, string Label)> ControlHints => new[]
	{
		( "attack1", "Swing" ),
	};

	public override bool ShouldAvoid => false;

	public override void OnControl( Player player )
	{
		base.OnControl( player );

		var menuOpen = MainMenu.IsOpen || StaffMenu.IsOpen || SpawnMenuHost.IsOpen
			|| PocketInventory.IsOpen || Sandbox.UI.Chat.IsOpen;
		if ( menuOpen ) return;

		if ( !player.IsValid() ) return;

		var jobId = JobManager.Current?.GetPlayerJobId( player.SteamId ) ?? "";
		if ( jobId != "miner" ) return;

		if ( !Input.Pressed( "attack1" ) ) return;
		if ( (float)timeSinceLastSwing < SwingCooldown ) return;

		timeSinceLastSwing = 0f;

		// Always fire swing FX so the player visibly swings even when no rock is
		// in front of them — feels like a real tool, not a "did I hit?" guessing
		// game. Hit detection runs after.
		SwingEffects();

		var node = MiningOreNode.FindLookedAt( player, MinerSettings.SwingRange, LookConeDot );
		if ( node == null ) return;

		MiningOreNode.RequestMine( node.GameObject.Id );
	}

	[Rpc.Broadcast]
	public void SwingEffects()
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Owner;
		if ( player.IsValid() && player.Controller.IsValid() && player.Controller.Renderer.IsValid() )
		{
			player.Controller.Renderer.Set( "holdtype_attack", 1 );
			player.Controller.Renderer.Set( "b_attack", true );
		}

		ViewModel?.RunEvent<ViewModel>( x => x.OnAttack() );
	}
}
