[Title( "Cars" ), Order( 100 ), Icon( "🚗" )]
public class CarsPage : BaseSpawnMenu
{
	protected override void Rebuild()
	{
		AddHeader( "#spawnmenu.section.local" );
		AddOption( "🚗", "All Cars", () => new CarsLocal() );
	}
}
