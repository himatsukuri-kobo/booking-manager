using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BookingManager.Pages.Account;

[AllowAnonymous]
public class LoginModel(SignInManager<IdentityUser> signIn, IWebHostEnvironment env) : PageModel
{
    public class InputModel
    {
        [Display(Name = "メールアドレス")]
        [Required(ErrorMessage = "{0}を入力してください")]
        [EmailAddress(ErrorMessage = "メールアドレスの形が正しくありません")]
        public string Email { get; set; } = "";

        [Display(Name = "パスワード")]
        [Required(ErrorMessage = "{0}を入力してください")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = "";
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    /// <summary>開発環境のときだけ、デモ用のログイン情報を画面に出す。</summary>
    public bool ShowDemoHint => env.IsDevelopment();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var result = await signIn.PasswordSignInAsync(Input.Email, Input.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/Admin");
        }

        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "ログインに続けて失敗したため、しばらくログインできません。5分ほど待ってからお試しください。"
            : "メールアドレスかパスワードが違います。");
        return Page();
    }
}
