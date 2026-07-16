using Facepunch;
using Sandbox.UI;

public sealed class SmartDoor : Component, Component.IPressable
{
	const float OpenDuration = 5.0f;
	const float ActivationPadding = 42.0f;

	[Sync( SyncFlags.FromHost )]
	public Guid CreatorId { get; set; }

	[Sync( SyncFlags.FromHost )]
	public List<Guid> AuthorizedPlayers { get; set; } = new();

	[Sync( SyncFlags.FromHost )]
	public List<string> AuthorizedJobs { get; set; } = new();

	[Sync( SyncFlags.FromHost )]
	public List<string> AuthorizedGangs { get; set; } = new();

	[Sync( SyncFlags.FromHost ), Change( nameof( OnOpenChanged ) )]
	public bool IsOpen { get; set; }

	private TimeUntil _closeTime;
	private readonly Dictionary<Component, bool> _componentEnabledStates = new();

	public Connection Creator => Connection.All.FirstOrDefault( x => x.Id == CreatorId );

	public bool IsManager( Connection connection )
	{
		if ( connection is null )
			return false;

		if ( connection.IsHost || AdminSystem.Current?.HasAdminAccess( connection ) == true )
			return true;

		return Creator == connection;
	}

	public bool HasAccess( Connection connection )
	{
		if ( connection is null )
			return false;

		if ( IsManager( connection ) || AuthorizedPlayers.Contains( connection.Id ) )
			return true;

		var data = PlayerData.For( connection );
		if ( !data.IsValid() )
			return false;

		if ( AuthorizedJobs.Any( x => string.Equals( x, data.JobDefinitionPath, StringComparison.OrdinalIgnoreCase ) ) )
			return true;

		return !string.IsNullOrWhiteSpace( data.GangName )
			&& AuthorizedGangs.Any( x => string.Equals( x, data.GangName, StringComparison.OrdinalIgnoreCase ) );
	}

	public IEnumerable<Connection> GetAuthorizedConnections()
	{
		return AuthorizedPlayers
			.Select( id => Connection.All.FirstOrDefault( c => c.Id == id ) )
			.Where( c => c is not null );
	}

	protected override void OnStart()
	{
		GameObject.Tags.Add( "interact" );
		GameObject.Tags.Add( "actionmenu" );
		ApplyOpenState();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost )
			return;

		if ( IsOpen )
		{
			if ( _closeTime )
				CloseSmartDoor();

			return;
		}

		var bounds = GetWorldBounds();
		if ( !bounds.HasValue )
			return;

		var expanded = bounds.Value.Grow( ActivationPadding );
		foreach ( var player in Scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || !HasAccess( player.Network.Owner ) )
				continue;

			if ( expanded.Contains( player.WorldPosition ) )
			{
				OpenSmartDoor();
				return;
			}
		}
	}

	[Rpc.Host]
	public void RequestGrantAccess( Guid connectionId )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		if ( connectionId == Guid.Empty )
			return;

		if ( CreatorId == Guid.Empty && Rpc.Caller is Connection caller )
			CreatorId = caller.Id;

		if ( !AuthorizedPlayers.Contains( connectionId ) )
			AuthorizedPlayers.Add( connectionId );

		Network.Refresh();
	}

	[Rpc.Host]
	public void RequestRevokeAccess( Guid connectionId )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		if ( connectionId == Guid.Empty || connectionId == CreatorId )
			return;

		AuthorizedPlayers.RemoveAll( id => id == connectionId );
		Network.Refresh();
	}

	[Rpc.Host]
	public void RequestGrantJobAccess( string jobDefinitionPath )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		if ( string.IsNullOrWhiteSpace( jobDefinitionPath ) || JobDefinition.Get( jobDefinitionPath ) is null )
			return;

		AddUnique( AuthorizedJobs, jobDefinitionPath );
		Network.Refresh();
	}

	[Rpc.Host]
	public void RequestRevokeJobAccess( string jobDefinitionPath )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		RemoveMatching( AuthorizedJobs, jobDefinitionPath );
		Network.Refresh();
	}

	[Rpc.Host]
	public void RequestGrantGangAccess( string gangName )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		var normalized = gangName?.Trim();
		if ( string.IsNullOrWhiteSpace( normalized ) )
			return;

		if ( GangManager.Current?.Gangs.Any( x => string.Equals( x.Name, normalized, StringComparison.OrdinalIgnoreCase ) ) != true )
			return;

		AddUnique( AuthorizedGangs, normalized );
		Network.Refresh();
	}

	[Rpc.Host]
	public void RequestRevokeGangAccess( string gangName )
	{
		if ( !CanManage( Rpc.Caller ) )
			return;

		RemoveMatching( AuthorizedGangs, gangName );
		Network.Refresh();
	}

	private bool CanManage( Connection connection )
	{
		return IsManager( connection );
	}

	static void AddUnique( List<string> list, string value )
	{
		var normalized = value?.Trim();
		if ( string.IsNullOrWhiteSpace( normalized ) )
			return;

		if ( !list.Any( x => string.Equals( x, normalized, StringComparison.OrdinalIgnoreCase ) ) )
			list.Add( normalized );
	}

	static void RemoveMatching( List<string> list, string value )
	{
		if ( string.IsNullOrWhiteSpace( value ) )
			return;

		list.RemoveAll( x => string.Equals( x, value.Trim(), StringComparison.OrdinalIgnoreCase ) );
	}

	private void OpenSmartDoor()
	{
		IsOpen = true;
		_closeTime = OpenDuration;
		ApplyOpenState();
	}

	private void CloseSmartDoor()
	{
		IsOpen = false;
		ApplyOpenState();
	}

	private void OnOpenChanged( bool oldValue, bool newValue )
	{
		ApplyOpenState();
	}

	private void ApplyOpenState()
	{
		if ( IsOpen )
		{
			SetComponentsEnabled<ModelRenderer>( false );
			SetComponentsEnabled<Collider>( false );
			return;
		}

		RestoreComponents<ModelRenderer>();
		RestoreComponents<Collider>();
	}

	private void SetComponentsEnabled<T>( bool enabled ) where T : Component
	{
		foreach ( var component in GameObject.GetComponentsInChildren<T>( true ) )
		{
			if ( !component.IsValid() || component == this )
				continue;

			if ( !_componentEnabledStates.ContainsKey( component ) )
				_componentEnabledStates[component] = component.Enabled;

			component.Enabled = enabled;
		}
	}

	private void RestoreComponents<T>() where T : Component
	{
		foreach ( var component in GameObject.GetComponentsInChildren<T>( true ) )
		{
			if ( !component.IsValid() || component == this )
				continue;

			component.Enabled = !_componentEnabledStates.TryGetValue( component, out var wasEnabled ) || wasEnabled;
		}
	}

	private BBox? GetWorldBounds()
	{
		var renderers = GameObject.GetComponentsInChildren<ModelRenderer>( true )
			.Where( x => x.IsValid() )
			.ToArray();

		if ( renderers.Length == 0 )
			return null;

		var bounds = renderers[0].Bounds;
		for ( var i = 1; i < renderers.Length; i++ )
		{
			bounds = bounds.AddBBox( renderers[i].Bounds );
		}

		return bounds;
	}

	bool Component.IPressable.CanPress( IPressable.Event e )
	{
		var player = GetPlayer( e );
		return player.IsValid() && IsManager( player.Network.Owner );
	}

	IPressable.Tooltip? Component.IPressable.GetTooltip( IPressable.Event e )
	{
		var player = GetPlayer( e );
		if ( player.IsValid() && IsManager( player.Network.Owner ) )
		{
			return new IPressable.Tooltip( "Smartdoor", "key", "E - manage access" );
		}

		return new IPressable.Tooltip( "Smartdoor", "key", HasAccess( player?.Network.Owner ) ? "Access granted" : "No access" );
	}

	bool Component.IPressable.Press( IPressable.Event e )
	{
		var player = GetPlayer( e );
		if ( !player.IsValid() || !IsManager( player.Network.Owner ) )
			return false;

		SmartDoorAccessPopup.Open( this );
		return true;
	}

	static Player GetPlayer( IPressable.Event e )
	{
		if ( !e.Source.IsValid() )
			return null;

		return e.Source.GameObject.Root.GetComponent<Player>();
	}
}
