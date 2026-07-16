public sealed class PickaxeWeapon : MeleeWeapon
{
	public PickaxeWeapon()
	{
		DisplayName = "Pickaxe";
		Damage = 18f;
		Range = 96f;
		SwingRadius = 8f;
		SwingDelay = 0.55f;
		MissSwingDelay = 0.65f;
		HoldType = Sandbox.Citizen.CitizenAnimationHelper.HoldTypes.Swing;
	}

	protected override bool WantsPrimaryAttack()
	{
		return Input.Pressed( "attack1" );
	}
}
