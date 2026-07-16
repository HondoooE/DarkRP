using Sandbox.UI;

[Icon( "door_front" )]
[Title( "#tool.name.smartdoor" )]
[ClassName( "smartdoor" )]
[Group( "#tool.group.building" )]
public class Smartdoor : ToolMode
{
	public override string Description => "Tag a prop as a Smartdoor and manage player access with E.";

	protected override void OnStart()
	{
		base.OnStart();

		RegisterAction( ToolInput.Primary, () => "Tag prop as Smartdoor", OnTagSmartdoor );
	}

	void OnTagSmartdoor()
	{
		var select = TraceSelect();
		if ( !select.IsValid() )
			return;

		var go = select.GameObject.Network.RootGameObject ?? select.GameObject.Root;
		if ( !go.IsValid() )
			return;

		if ( go.Tags.Has( "world" ) || !CanUseToolOn( go ) )
			return;

		var smartDoor = go.GetComponent<SmartDoor>();
		if ( !smartDoor.IsValid() )
		{
			smartDoor = go.AddComponent<SmartDoor>();
			if ( Player.Network.Owner is not null )
				smartDoor.CreatorId = Player.Network.Owner.Id;

			go.Tags.Add( "interact" );
			go.Tags.Add( "actionmenu" );

			Notices.SendNotice( Player.Network.Owner, "key", Color.Green, "Smartdoor created. Press E to manage access.", 4 );
			ShootEffects( select );
			return;
		}

		if ( smartDoor.IsManager( Player.Network.Owner ) )
		{
			Notices.SendNotice( Player.Network.Owner, "key", Color.Green, "Smartdoor already exists. Press E to manage access.", 4 );
			ShootEffects( select );
		}
		else
		{
			Notices.SendNotice( Player.Network.Owner, "key", Color.Yellow, "This prop is already a Smartdoor.", 4 );
		}
	}
}
