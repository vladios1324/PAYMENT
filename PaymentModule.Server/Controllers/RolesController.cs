using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Authorize(Roles = "admin,accountant")]
[Route("api/[controller]")]
public class RolesController : ControllerBase
{
    private readonly DatabaseManager _db;

    public RolesController(DatabaseManager db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Roles
            .Select(r => new { r.Id, r.Code, r.Name, r.Description })
            .ToListAsync();
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(uint id)
    {
        var item = await _db.Roles
            .Where(r => r.Id == id)
            .Select(r => new { r.Id, r.Code, r.Name, r.Description })
            .FirstOrDefaultAsync();
        return item is null ? NotFound("Роль не найдена.") : Ok(item);
    }
}
