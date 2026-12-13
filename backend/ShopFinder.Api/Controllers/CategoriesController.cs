using Microsoft.AspNetCore.Mvc;
using ShopFinder.Core;

namespace ShopFinder.Api.Controllers;

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController : ControllerBase
{
    /// <summary>Business types the user can pick.</summary>
    [HttpGet]
    public IActionResult Get() =>
        Ok(Categories.Businesses.Select(c => new { key = c.Key, labelEn = c.LabelEn, labelAr = c.LabelAr }));
}
