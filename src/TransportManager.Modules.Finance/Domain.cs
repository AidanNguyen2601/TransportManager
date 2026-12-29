using System.Text;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Finance;

public enum StatementKind { Receivable = 0, Payable = 1 }
public enum StatementStatus { Draft = 0, Issued = 1, PartiallyPaid = 2, Paid = 3, Cancelled = 4 }

/// <summary>Bảng kê công nợ: gom các dòng doanh thu (phải thu) hoặc chi phí (phải trả) của một đối tác.</summary>
public class Statement : Entity
{
    public string Code { get; set; } = "";
    public StatementKind Kind { get; set; }
    public Guid PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }                    // chưa VAT
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
    public decimal Paid { get; set; }
    public StatementStatus Status { get; set; }
    /// <summary>Nội dung chuyển khoản để đối soát.</summary>
    public string PaymentRef { get; set; } = "";
    public string? ExternalInvoiceNo { get; set; }         // số hoá đơn điện tử phát hành ở hệ thống khác
    public string? Note { get; set; }
    public decimal Remaining => Total - Paid;
    public bool IsOpen => Status is StatementStatus.Issued or StatementStatus.PartiallyPaid;
}

public enum PaymentMethod { BankTransfer = 0, Cash = 1, Offset = 2 }
public enum PaymentStatus { Pending = 0, Confirmed = 1, Rejected = 2 }

public class Payment : Entity
{
    public Guid StatementId { get; set; }
    public Statement? Statement { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public DateOnly PaidOn { get; set; }
    public string? Reference { get; set; }
    public PaymentStatus Status { get; set; }
    public bool ReportedByCustomer { get; set; }
    public Guid? ConfirmedBy { get; set; }
    public string? RejectReason { get; set; }
}

public static class FinanceModel
{
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<Statement>(e =>
        {
            e.ToTable("statements", "finance"); e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => x.PaymentRef).IsUnique(); e.HasIndex(x => new { x.PartnerId, x.Status }); e.HasIndex(x => new { x.Kind, x.Status, x.DueDate });
            e.Property(x => x.Amount).HasPrecision(18, 0); e.Property(x => x.Vat).HasPrecision(18, 0); e.Property(x => x.Total).HasPrecision(18, 0); e.Property(x => x.Paid).HasPrecision(18, 0);
            e.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.Remaining); e.Ignore(x => x.IsOpen);
        });
        mb.Entity<Payment>(e =>
        {
            e.ToTable("payments", "finance"); e.HasIndex(x => x.Status); e.Property(x => x.Amount).HasPrecision(18, 0);
            e.HasOne(x => x.Statement).WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<Charge>().HasOne<Statement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Chuỗi VietQR (chuẩn EMVCo của NAPAS).</summary>
public static class VietQr
{
    public const string NapasGuid = "A000000727";

    public static string Build(string bankBin, string accountNo, decimal? amount, string? addInfo)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(bankBin ?? "", @"^\d{6}$")) throw new ArgumentException("BIN ngân hàng phải gồm 6 chữ số.");
        if (string.IsNullOrWhiteSpace(accountNo)) throw new ArgumentException("Thiếu số tài khoản.");
        var beneficiary = Tlv("00", bankBin!) + Tlv("01", accountNo.Trim());
        var merchant = Tlv("00", NapasGuid) + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");
        var sb = new StringBuilder();
        sb.Append(Tlv("00", "01"));
        sb.Append(Tlv("01", amount is > 0 ? "12" : "11"));
        sb.Append(Tlv("38", merchant));
        sb.Append(Tlv("53", "704"));
        if (amount is > 0) sb.Append(Tlv("54", decimal.Round(amount.Value, 0).ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
        sb.Append(Tlv("58", "VN"));
        var info = CleanInfo(addInfo);
        if (info.Length > 0) sb.Append(Tlv("62", Tlv("08", info)));
        sb.Append("6304");
        sb.Append(Crc16(sb.ToString()).ToString("X4"));
        return sb.ToString();
    }

    private static string Tlv(string id, string value) => id + value.Length.ToString("00") + value;

    /// <summary>Nội dung chuyển khoản: bỏ dấu, chỉ giữ chữ, số và khoảng trắng, tối đa 25 ký tự.</summary>
    public static string CleanInfo(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var t = TextUtil.Normalize(s).ToUpperInvariant();
        var chars = t.Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ').ToArray();
        var r = System.Text.RegularExpressions.Regex.Replace(new string(chars), " +", " ").Trim();
        return r.Length > 25 ? r[..25].TrimEnd() : r;
    }

    /// <summary>CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF).</summary>
    public static ushort Crc16(string data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(data))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }
}
