namespace EbayManager.Api.Entities;

public enum UserRole
{
    SystemAdmin = 0,
    TeamAdmin = 1,
    Employee = 2,
    /// <summary>Kế toán: xem toàn team + nhập COGS/đối chiếu; read-only với vận hành (đơn/chat/listing).</summary>
    Accountant = 3
}
