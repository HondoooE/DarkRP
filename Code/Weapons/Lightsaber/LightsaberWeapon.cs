public sealed class LightsaberWeapon : MeleeWeapon
{
	GameObject trackedViewModel;
	GameObject trackedWorldModel;
	bool needsViewModelSnap;
	bool needsWorldModelSnap;

	public LightsaberWeapon()
	{
		DisplayName = "Lightsaber";
		Damage = 55f;
		Range = 104f;
		SwingRadius = 12f;
		SwingDelay = 0.35f;
		MissSwingDelay = 0.45f;
		HoldType = Sandbox.Citizen.CitizenAnimationHelper.HoldTypes.Swing;
	}

	protected override bool WantsPrimaryAttack()
	{
		return Input.Pressed( "attack1" );
	}

	public override void OnFrameUpdate( Player player )
	{
		base.OnFrameUpdate( player );
		SnapCreatedModelsOpen();
	}

	void SnapCreatedModelsOpen()
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( ViewModel != trackedViewModel )
		{
			trackedViewModel = ViewModel;
			needsViewModelSnap = ViewModel.IsValid();
		}

		if ( needsViewModelSnap && ViewModel.IsValid() && TrySnapBladeOpen( ViewModel ) )
			needsViewModelSnap = false;

		if ( WorldModel != trackedWorldModel )
		{
			trackedWorldModel = WorldModel;
			needsWorldModelSnap = WorldModel.IsValid();
		}

		if ( needsWorldModelSnap && WorldModel.IsValid() && TrySnapBladeOpen( WorldModel ) )
			needsWorldModelSnap = false;
	}

	static bool TrySnapBladeOpen( GameObject root )
	{
		var renderer = FindLightsaberRenderer( root );
		if ( !renderer.IsValid() || !renderer.SceneModel.IsValid() )
			return false;

		renderer.UseAnimGraph = false;
		renderer.Sequence.Name = "LS_open";
		renderer.Sequence.Looping = false;
		renderer.Sequence.Blending = false;

		if ( renderer.Sequence.Duration <= 0f )
			return false;

		renderer.Sequence.Time = 0f;
		return true;
	}

	static SkinnedModelRenderer FindLightsaberRenderer( GameObject root )
	{
		if ( !root.IsValid() )
			return null;

		foreach ( var renderer in root.GetComponentsInChildren<SkinnedModelRenderer>( true ) )
		{
			if ( !renderer.IsValid() )
				continue;

			if ( renderer.GameObject.Name == "Lightsaber" )
				return renderer;

			var modelName = renderer.Model?.ResourceName ?? renderer.Model?.Name ?? string.Empty;
			if ( modelName.Contains( "lightsaber", StringComparison.OrdinalIgnoreCase ) )
				return renderer;
		}

		return null;
	}
}
