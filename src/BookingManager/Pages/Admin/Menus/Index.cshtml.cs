using BookingManager.Data;
using BookingManager.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Menus;

public class IndexModel(AppDbContext db) : PageModel
{
    public List<Menu> Menus { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Menus = await db.Menus.AsNoTracking().Include(m => m.Staff).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync();
    }
}
