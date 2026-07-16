public sealed class KeypadCrackerWeapon : BaseCarryable
{
	public override bool ShouldAvoid => true;

	public KeypadCrackerWeapon()
	{
		DisplayName = "Keypad Cracker";
		HoldType = Sandbox.Citizen.CitizenAnimationHelper.HoldTypes.HoldItem;
	}

	public override void OnControl( Player player )
	{
		if ( !player.IsValid() || !player.GameObject.IsValid() )
			return;

		player.HandleDoorLockpickInput();
	}
}
