namespace Sandbox;

public sealed class WeedDealerManager : GameObjectSystem<WeedDealerManager>
{
	private readonly Dictionary<Guid, BuyerState> buyerStates = new();
	private float hostFloatingBase;
	private RealTimeSince timeSinceLastJitter;
	private RealTimeSince timeSinceLastTick;

	private const float BroadcastIntervalSeconds = 1.5f;

	private sealed class BuyerState
	{
		public float CurrentPrice;
		public RealTimeSince TimeSinceLastBroadcast;
	}

	private static readonly Dictionary<Guid, int> clientBuyerPrices = new();

	public static int GetClientPriceForBuyer( Guid buyerId )
	{
		return clientBuyerPrices.TryGetValue( buyerId, out var price )
			? price
			: (int)MathF.Round( WeedDealerSettings.BasePrice );
	}

	public WeedDealerManager( Scene scene ) : base( scene )
	{
		hostFloatingBase = WeedDealerSettings.BasePrice;
		Listen( Stage.StartUpdate, 0, OnTick, "Weed price tick" );
	}

	private BuyerState GetOrCreateState( Guid buyerId )
	{
		if ( buyerStates.TryGetValue( buyerId, out var state ) )
			return state;

		state = new BuyerState
		{
			CurrentPrice = hostFloatingBase
		};

		buyerStates[buyerId] = state;
		return state;
	}

	public int GetCurrentPrice( Guid buyerId )
	{
		var state = GetOrCreateState( buyerId );
		var clamped = Math.Clamp( state.CurrentPrice, WeedDealerSettings.MinPrice, WeedDealerSettings.MaxPrice );
		return (int)MathF.Round( clamped );
	}

	private void OnTick()
	{
		if ( !Networking.IsHost )
			return;

		if ( (float)timeSinceLastTick < 0.25f )
			return;

		var dt = (float)timeSinceLastTick;
		timeSinceLastTick = 0f;

		if ( WeedDealerSettings.PeriodSeconds > 0f && (float)timeSinceLastJitter >= WeedDealerSettings.PeriodSeconds )
		{
			timeSinceLastJitter = 0f;
			var jitter = (Game.Random.Float() * 2f - 1f) * WeedDealerSettings.PeriodJitterPercent;
			hostFloatingBase = Math.Clamp(
				WeedDealerSettings.BasePrice * (1f + jitter),
				WeedDealerSettings.MinPrice,
				WeedDealerSettings.MaxPrice
			);
		}

		foreach ( var (buyerId, state) in buyerStates )
		{
			if ( state.CurrentPrice < hostFloatingBase )
			{
				state.CurrentPrice = MathF.Min(
					hostFloatingBase,
					state.CurrentPrice + WeedDealerSettings.RecoveryPerSecond * dt
				);
			}
			else if ( state.CurrentPrice > hostFloatingBase )
			{
				state.CurrentPrice = MathF.Max(
					hostFloatingBase,
					state.CurrentPrice - WeedDealerSettings.RecoveryPerSecond * dt
				);
			}

			if ( (float)state.TimeSinceLastBroadcast >= BroadcastIntervalSeconds )
			{
				state.TimeSinceLastBroadcast = 0f;
				BroadcastBuyerPrice( buyerId, GetCurrentPrice( buyerId ) );
			}
		}
	}

	public int ApplySaleAndComputePayout( Guid buyerId, int bagsSold )
	{
		if ( !Networking.IsHost || bagsSold <= 0 )
			return 0;

		var state = GetOrCreateState( buyerId );
		var snapshotPrice = GetCurrentPrice( buyerId );
		var total = bagsSold * snapshotPrice;

		var totalDrop = bagsSold * WeedDealerSettings.DropPerBag;
		state.CurrentPrice = MathF.Max( WeedDealerSettings.MinPrice, state.CurrentPrice - totalDrop );

		BroadcastBuyerPrice( buyerId, GetCurrentPrice( buyerId ) );
		state.TimeSinceLastBroadcast = 0f;
		return total;
	}

	[Rpc.Broadcast]
	private static void BroadcastBuyerPrice( Guid buyerId, int price )
	{
		clientBuyerPrices[buyerId] = price;
	}
}
