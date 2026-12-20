using System.ComponentModel.DataAnnotations;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class PayoutRequestViewModel
{
    [Range(1, 10000000)]
    public decimal Amount { get; set; }
    public PayoutMethod Method { get; set; } = PayoutMethod.Sbp;
    [Required]
    [StringLength(200)]
    public string Destination { get; set; } = string.Empty;
}
