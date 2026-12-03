using BookingManager.Data;
using BookingManager.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Menus;

public class EditModel(AppDbContext db) : PageModel
{
    [BindProperty] public Menu Menu { get; set; } = new();
    [BindProperty] public List<int> StaffIds { get; set; } = [];
    public List<Staff> AllStaff { get; private set; } = [];
    public bool IsNew => Menu.Id == 0;
    public bool HasReservations { get; private set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        AllStaff = await db.Staff.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
        if (id is null)
        {
            Menu.SortOrder = (await db.Menus.MaxAsync(m => (int?)m.SortOrder) ?? 0) + 1;
            return Page();
        }

        var menu = await db.Menus.Include(m => m.Staff).FirstOrDefaultAsync(m => m.Id == id);
        if (menu is null) return NotFound();
        Menu = menu;
        StaffIds = menu.Staff.Select(s => s.Id).ToList();
        HasReservations = await db.Reservations.AnyAsync(r => r.MenuId == menu.Id);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Menu.Name = Menu.Name?.Trim() ?? "";
        ModelState.Remove("Menu.Staff");
        if (!ModelState.IsValid)
        {
            AllStaff = await db.Staff.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            return Page();
        }

        Menu menu;
        if (IsNew)
        {
            menu = new Menu();
            db.Menus.Add(menu);
        }
        else
        {
            menu = await db.Menus.Include(m => m.Staff).FirstOrDefaultAsync(m => m.Id == Menu.Id) ?? throw new InvalidOperationException();
        }

        menu.Name = Menu.Name;
        menu.Description = Menu.Description;
        menu.DurationMinutes = Menu.DurationMinutes;
        menu.Price = Menu.Price;
        menu.SortOrder = Menu.SortOrder;
        menu.IsActive = Menu.IsActive;
        menu.Capacity = Menu.Capacity;
        menu.AllowNomination = Menu.AllowNomination;
        menu.FixedStartTimes = string.IsNullOrWhiteSpace(Menu.FixedStartTimes) ? null : Menu.FixedStartTimes.Trim();
        menu.ImagePath = string.IsNullOrWhiteSpace(Menu.ImagePath) ? null : Menu.ImagePath.Trim();
        var staff = await db.Staff.Where(s => StaffIds.Contains(s.Id)).ToListAsync();
        menu.Staff.Clear();
        menu.Staff.AddRange(staff);

        await db.SaveChangesAsync();
        TempData["Message"] = $"メニュー「{Menu.Name}」を保存しました。";
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var menu = await db.Menus.FindAsync(id);
        if (menu is null) return NotFound();
        if (await db.Reservations.AnyAsync(r => r.MenuId == id))
        {
            TempData["Message"] = "予約が入っているメニューは削除できません。「受付中」を外して停止してください。";
            return RedirectToPage(new { id });
        }

        db.Menus.Remove(menu);
        await db.SaveChangesAsync();
        TempData["Message"] = $"メニュー「{menu.Name}」を削除しました。";
        return RedirectToPage("Index");
    }
}
