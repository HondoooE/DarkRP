using Sandbox.UI;

public sealed partial class GameManager
{
	const long BobSteamId = -1001L;
	static readonly Guid BobPlayerId = new( "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" );

	[ConCmd( "darkrp.debug.spawnbob", ConVarFlags.Server, Help = "Spawn the AFK test player Bob." )]
	public static void SpawnBobCommand()
	{
		if ( !Networking.IsHost || Current is null )
			return;

		Current.SpawnBob();
	}

	[ConCmd( "darkrp.debug.removebob", ConVarFlags.Server, Help = "Remove the AFK test player Bob." )]
	public static void RemoveBobCommand()
	{
		if ( !Networking.IsHost || Current is null )
			return;

		Current.RemoveBob();
	}

	public void SpawnBob( Connection requester = null )
	{
		Assert.True( Networking.IsHost, "Only the host may spawn Bob." );

		var playerData = GetOrCreateBobPlayerData();
		SpawnPlayer( playerData );
		ConfigureBobPlayer();
		PlaceBobNearPlayer( requester );

		Scene.Get<Chat>()?.AddSystemText( "Bob has joined the game.", "person" );
	}

	public void RemoveBob()
	{
		Assert.True( Networking.IsHost, "Only the host may remove Bob." );

		foreach ( var player in Scene.GetAll<Player>().Where( x => x.PlayerId == BobPlayerId ).ToArray() )
		{
			player.GameObject.Destroy();
		}

		var playerData = PlayerData.For( BobPlayerId );
		if ( playerData.IsValid() )
		{
			playerData.GameObject.Destroy();
		}

		Scene.Get<Chat>()?.AddSystemText( "Bob has left the game.", "person" );
	}

	PlayerData GetOrCreateBobPlayerData()
	{
		var existing = PlayerData.For( BobPlayerId );
		if ( existing.IsValid() )
			return existing;

		var go = new GameObject( true, "PlayerInfo - Bob" );
		var data = go.AddComponent<PlayerData>();
		data.SteamId = BobSteamId;
		data.PlayerId = BobPlayerId;
		data.DisplayName = "Bob";
		data.SetJob( JobDefinition.DefaultResourcePath, "Citizen" );

		go.NetworkSpawn( null );
		go.Network.SetOwnerTransfer( OwnerTransfer.Fixed );

		return data;
	}

	void PlaceBobNearPlayer( Connection requester )
	{
		var bob = Player.For( BobPlayerId );
		if ( !bob.IsValid() )
			return;

		var anchor = Player.FindForConnection( requester )
			?? Scene.GetAll<Player>().FirstOrDefault( x => x.IsValid() && x.PlayerId != BobPlayerId && x.Network.Owner is not null );

		if ( !anchor.IsValid() )
			return;

		var right = anchor.EyeTransform.Right;
		if ( right.Length < 0.1f )
			right = anchor.WorldRotation.Right;

		var position = anchor.WorldPosition + right.Normal * 96.0f + Vector3.Up * 4.0f;
		bob.WorldPosition = position;
		bob.WorldRotation = anchor.WorldRotation;
		bob.GameObject.Transform.ClearInterpolation();

		if ( bob.Controller.IsValid() && bob.Controller.Body.IsValid() )
		{
			bob.Controller.Body.Velocity = Vector3.Zero;
			bob.Controller.Body.AngularVelocity = Vector3.Zero;
		}
	}

	void ConfigureBobPlayer()
	{
		var bob = Player.For( BobPlayerId );
		if ( !bob.IsValid() )
			return;

		bob.GameObject.Name = "Bob";
		bob.GameObject.Tags.Add( "player" );
		bob.GameObject.Tags.Add( "test_player" );

		if ( bob.Controller.IsValid() )
		{
			bob.Controller.UseInputControls = false;
			bob.Controller.UseLookControls = false;
			bob.Controller.UseCameraControls = false;
			bob.Controller.UseAnimatorControls = false;
			bob.Controller.EnablePressing = false;
			bob.Controller.Enabled = false;
		}

		if ( bob.Body.IsValid() )
		{
			var dresser = bob.Body.GetComponentInChildren<Dresser>( true );
			if ( dresser.IsValid() )
			{
				dresser.Source = Dresser.ClothingSource.Manual;
			}
		}

		var rigidbody = bob.GetComponent<Rigidbody>();
		if ( rigidbody.IsValid() )
		{
			rigidbody.MotionEnabled = false;
			rigidbody.Velocity = Vector3.Zero;
			rigidbody.AngularVelocity = Vector3.Zero;
		}

		foreach ( var voice in bob.GetComponentsInChildren<SandboxVoice>( true ) )
		{
			voice.Enabled = false;
		}
	}
}
