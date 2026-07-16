
[Icon( "🔗" )]
[Title( "#tool.name.linker" )]
[ClassName( "linker" )]
[Group( "#tool.group.constraints" )]
public class LinkerTool : BaseConstraintToolMode
{
	public const int MaxBulkLinks = 256;

	public override string Description => Stage == 1 ? "#tool.hint.linker.stage1" : "#tool.hint.linker.stage0";
	public override string PrimaryAction => Stage == 1 ? "#tool.hint.linker.finish" : "#tool.hint.linker.source";
	public override string ReloadAction => "#tool.hint.linker.remove";

	protected override IEnumerable<GameObject> FindConstraints( GameObject linked, GameObject target )
	{
		foreach ( var link in linked.GetComponentsInChildren<ManualLink>( true ) )
			if ( linked == target || link.Body?.Root == target )
				yield return link.GameObject;
	}

	protected override void CreateConstraint( SelectionPoint point1, SelectionPoint point2 )
	{
		var (go1, go2) = CreateLinkPair( point1.GameObject, point2.GameObject );

		var undo = Player.Undo.Create();
		undo.Name = "Link";
		undo.Add( go1 );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	public void LinkAllProps()
	{
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !player.IsValid() )
			return;

		if ( !TryUseToolActionCooldown() )
			return;

		var roots = Game.ActiveScene.GetAllComponents<Prop>()
			.Select( x => x.GameObject.Network.RootGameObject ?? x.GameObject.Root )
			.Where( IsBulkLinkCandidate )
			.Distinct()
			.Take( MaxBulkLinks )
			.ToList();

		if ( roots.Count < 2 )
		{
			Sandbox.UI.Notices.SendNotice( Rpc.Caller, "link", Color.Yellow, "Der skal være mindst 2 props at linke.", 3 );
			return;
		}

		var created = new List<GameObject>();

		for ( int i = 1; i < roots.Count; i++ )
		{
			var previous = roots[i - 1];
			var current = roots[i];

			if ( HasManualLinkBetween( previous, current ) )
				continue;

			var (go1, go2) = CreateLinkPair( previous, current );
			created.Add( go1 );
			created.Add( go2 );
		}

		if ( created.Count == 0 )
		{
			Sandbox.UI.Notices.SendNotice( Rpc.Caller, "link", Color.Yellow, "Dine props er allerede linket.", 3 );
			return;
		}

		var undo = player.Undo.Create();
		undo.Name = "Link alle props";

		foreach ( var go in created )
			undo.Add( go );

		CheckContraptionStats( roots[0] );
		Sandbox.UI.Notices.SendNotice( Rpc.Caller, "link", Color.Cyan, $"Linkede {roots.Count} props.", 3 );
	}

	bool IsBulkLinkCandidate( GameObject go )
	{
		if ( !go.IsValid() ) return false;
		if ( go.Tags.Has( "world" ) || go.Tags.Has( "player" ) ) return false;
		if ( go.GetComponent<MapInstance>() is not null ) return false;
		if ( !CanUseToolOn( go ) ) return false;

		return go.GetComponentInChildren<Prop>( true ).IsValid();
	}

	static bool HasManualLinkBetween( GameObject a, GameObject b )
	{
		foreach ( var link in a.GetComponentsInChildren<ManualLink>( true ) )
		{
			if ( link.Body?.Root == b.Root )
				return true;
		}

		return false;
	}

	(GameObject, GameObject) CreateLinkPair( GameObject a, GameObject b )
	{
		var go1 = new GameObject( a, false, "link" );
		var go2 = new GameObject( b, false, "link" );

		var link1 = go1.AddComponent<ManualLink>();
		var link2 = go2.AddComponent<ManualLink>();

		link1.Body = go2;
		link2.Body = go1;

		go2.NetworkSpawn();
		go1.NetworkSpawn();

		Track( go1, go2 );
		return (go1, go2);
	}
}
