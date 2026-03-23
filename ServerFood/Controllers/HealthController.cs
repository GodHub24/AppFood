using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ServerFood.Controllers
{
    [ApiController]
    [AllowAnonymous]
    [Route("healthz")]
    public sealed class HealthController : ControllerBase
    {
        [HttpGet]
        public IActionResult Get()
        {
            return Ok(new
            {
                status = "ok",
                timestampUtc = DateTime.UtcNow
            });
        }
    }
}
