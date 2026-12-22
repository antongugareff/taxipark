using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Security;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.Customer)]
[Route("api/customer")]
public sealed class CustomerApiController : ControllerBase
{
    private readonly GeocodingService _geocoding;
    private readonly OrderPreviewService _preview;

    public CustomerApiController(GeocodingService geocoding, OrderPreviewService preview)
    {
        _geocoding = geocoding;
        _preview = preview;
    }

    [HttpGet("geocode")]
    public async Task<IActionResult> Geocode(string? query, CancellationToken cancellationToken)
    {
        var suggestions = await _geocoding.SearchAsync(query ?? string.Empty, cancellationToken);
        return Ok(suggestions);
    }

    [HttpGet("reverse")]
    public async Task<IActionResult> Reverse(double latitude, double longitude, CancellationToken cancellationToken)
    {
        var address = await _geocoding.ReverseAsync(latitude, longitude, cancellationToken);
        return Ok(new { address });
    }

    [HttpPost("orders/preview")]
    public async Task<IActionResult> Preview([FromBody] OrderPreviewRequest request)
    {
        var result = await _preview.PreviewAsync(request);
        return Ok(result);
    }
}
