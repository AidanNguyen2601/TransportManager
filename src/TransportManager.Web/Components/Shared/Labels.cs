using TransportManager.Modules.Finance;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using MudBlazor;

namespace TransportManager.Web.Components.Shared;

/// <summary>Tên hiển thị và màu trạng thái cho các phân hệ.</summary>
public static class L
{
    public static (string, Color) Of(OrderStatus s) => (SalesText.Status(s), s switch
    {
        OrderStatus.Requested => Color.Warning, OrderStatus.Confirmed => Color.Info, OrderStatus.Planned => Color.Primary, OrderStatus.InTransit => Color.Secondary,
        OrderStatus.Delivered => Color.Success, OrderStatus.Completed => Color.Success, _ => Color.Default
    });
    public static (string, Color) Of(QuoteStatus s) => (SalesText.Quote(s), s switch { QuoteStatus.Draft => Color.Default, QuoteStatus.Sent => Color.Info, QuoteStatus.Accepted => Color.Success, QuoteStatus.Rejected => Color.Error, _ => Color.Warning });
    public static (string, Color) Of(TripStatus s) => (TripService.StatusName(s), s switch { TripStatus.Planned => Color.Warning, TripStatus.Assigned => Color.Info, TripStatus.InProgress => Color.Secondary, TripStatus.Completed => Color.Success, _ => Color.Default });
    public static (string, Color) Of(StopStatus s) => (TripService.StopName(s), s switch { StopStatus.Pending => Color.Default, StopStatus.Arrived => Color.Info, StopStatus.Done => Color.Success, _ => Color.Error });
    public static (string, Color) Of(ExpenseStatus s) => (TripService.ExpenseName(s), s switch { ExpenseStatus.Pending => Color.Warning, ExpenseStatus.Approved => Color.Success, _ => Color.Error });
    public static (string, Color) Of(VehicleStatus s) => (FleetService.StatusName(s), s switch { VehicleStatus.Active => Color.Success, VehicleStatus.Maintenance => Color.Warning, _ => Color.Default });
    public static (string, Color) Of(DriverStatus s) => (FleetService.StatusName(s), s switch { DriverStatus.Active => Color.Success, DriverStatus.OnLeave => Color.Warning, _ => Color.Default });
    public static (string, Color) Of(ShipmentStatus s) => (ShipmentService.StatusName(s), s switch { ShipmentStatus.Booked => Color.Info, ShipmentStatus.Departed => Color.Secondary, ShipmentStatus.Arrived => Color.Primary, ShipmentStatus.Closed => Color.Success, _ => Color.Default });
    public static (string, Color) Of(CustomsChannel c) => (ShipmentService.ChannelName(c), c switch { CustomsChannel.Green => Color.Success, CustomsChannel.Yellow => Color.Warning, CustomsChannel.Red => Color.Error, _ => Color.Default });
    public static (string, Color) Of(DocStatus s) => (ShipmentService.DocStatusName(s), s switch { DocStatus.Received => Color.Info, DocStatus.Approved => Color.Success, _ => Color.Warning });
    public static (string, Color) Of(StatementStatus s) => (StatementService.StatusName(s), s switch { StatementStatus.Draft => Color.Default, StatementStatus.Issued => Color.Warning, StatementStatus.PartiallyPaid => Color.Info, StatementStatus.Paid => Color.Success, _ => Color.Default });
    public static (string, Color) Of(PaymentStatus s) => (StatementService.PaymentStatusName(s), s switch { PaymentStatus.Pending => Color.Warning, PaymentStatus.Confirmed => Color.Success, _ => Color.Error });

    public static string ModeIcon(TransportMode m) => m switch
    {
        TransportMode.SeaFcl or TransportMode.SeaLcl => Icons.Material.Outlined.DirectionsBoat, TransportMode.Air => Icons.Material.Outlined.Flight,
        TransportMode.Express => Icons.Material.Outlined.RocketLaunch, TransportMode.CrossBorder => Icons.Material.Outlined.Public, _ => Icons.Material.Outlined.LocalShipping
    };
    public static string Period(int p) => SharedKernel.Period.Text(p);
}
