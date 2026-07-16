namespace Sandbox;

public sealed class NetworkSession : Component
{
	const int MaxPlayers = 64;
	const string ServerName = "Nexuu DarkRP";

	protected override void OnStart()
	{
		EnsureLobby();
	}

	public static void EnsureLobby()
	{
		if ( Networking.IsActive )
			return;

		Networking.CreateLobby( new Sandbox.Network.LobbyConfig
		{
			Privacy = Sandbox.Network.LobbyPrivacy.Public,
			MaxPlayers = MaxPlayers,
			Name = ServerName,
			DestroyWhenHostLeaves = true
		} );
	}
}
