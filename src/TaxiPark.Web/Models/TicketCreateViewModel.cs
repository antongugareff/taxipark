using System.ComponentModel.DataAnnotations;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class TicketCreateViewModel
{
    public Guid? OrderId { get; set; }
    public Guid? ChargeId { get; set; }
    public TicketType Type { get; set; } = TicketType.Other;
    [Required]
    [StringLength(200)]
    public string Subject { get; set; } = string.Empty;
    [Required]
    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;
}
