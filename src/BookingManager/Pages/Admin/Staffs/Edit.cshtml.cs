using BookingManager.Data;
using BookingManager.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Staffs;

public class EditModel(AppDbContext db) : PageModel
{
    [BindProperty] public Models.Staff Item { get; set; } = new();
    [BindProperty] public List<int> MenuIds { get; set; } = [];
    [BindProperty] public List<DayOfWeek> OffDays { get; set; } = [];

    public List<Menu> AllMenus { get; private set; } = [];
    public string StaffLabel { get; private set; } = "スタッフ";
    public bool IsNew => Item.Id == 0;

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        await LoadListsAsync();
        if (id is null)
        {
            Item.SortOrder = (await db.Staff.MaxAsync(s => (int?)s.SortOrder) ?? 0) + 1;
            MenuIds = AllMenus.Select(m => m.Id).ToList();
            return Page();
        }

        var staff = await db.Staff.Include(s => s.Menus).FirstOrDefaultAsync(s => s.Id == id);
        if (staff is null) return NotFound();
        Item = staff;
        MenuIds = staff.Menus.Select(m => m.Id).ToList();
        OffDays = Enum.GetValues<DayOfWeek>().Where(staff.IsOffOn).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        ModelState.Remove("Item.Menus");
        Item.Name = Item.Name?.Trim() ?? "";
        if (!ModelState.IsValid)
        {
            await LoadListsAsync();
            return Page();
        }

        Models.Staff staff;
        if (IsNew)
        {
            staff = new Models.Staff();
            db.Staff.Add(staff);
        }
        else
        {
            staff = await db.Staff.Include(s => s.Menus).FirstOrDefaultAsync(s => s.Id == Item.Id) ?? throw new InvalidOperationException();
        }

        staff.Name = Item.Name;
        staff.Role = Item.Role;
        staff.Bio = Item.Bio;
        staff.Color = Item.Color;
        staff.SortOrder = Item.SortOrder;
        staff.IsActive = Item.IsActive;
        staff.OffDaysMask = 0;
        foreach (var d in OffDays) staff.SetOff(d, true);

        var menus = await db.Menus.Where(m => MenuIds.Contains(m.Id)).ToListAsync();
        staff.Menus.Clear();
        staff.Menus.AddRange(menus);

        await db.SaveChangesAsync();
        TempData["Message"] = $"「{staff.Name}」を保存しました。すでに入っている予約はそのままです。";
        return RedirectToPage("Index");
    }

    private async Task LoadListsAsync()
    {
        AllMenus = await db.Menus.AsNoTracking().OrderBy(m => m.SortOrder).ToListAsync();
        StaffLabel = (await db.ShopSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync())?.StaffLabel ?? "スタッフ";
    }
}
