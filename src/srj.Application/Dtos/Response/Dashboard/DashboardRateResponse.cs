namespace srj.Application.Dtos.Response.Dashboard;

public class DashboardRateResponse
{
    public DateOnly PriceDate { get; set; }

    public GoldDashboardRate? Gold { get; set; }

    public SilverDashboardRate? Silver { get; set; }
}

public class GoldDashboardRate
{
    public decimal SellPrice24K { get; set; }

    public decimal BuyPrice24K { get; set; }

    public decimal SellPrice22K { get; set; }

    public decimal SellPrice20K { get; set; }

    public decimal SellPrice18K { get; set; }
}

public class SilverDashboardRate
{
    public decimal SellPriceSilly { get; set; }

    public decimal BuyPriceSilly { get; set; }
}