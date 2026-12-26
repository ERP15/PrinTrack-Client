# PrintTrack — Login Credentials (Test / Demo Accounts)

> **Security Notice:** No real API keys, database passwords, or plaintext passwords are stored in this file.

## Accounts

| Role | Username | Email | Password | What This Role Can Access |
| --- | --- | --- | --- | --- |
| **Admin / Owner** | `admin2` | **TO CONFIRM** | **TO CONFIRM** | Full management access: Dashboard, Inventory Management, Analytics & Forecasting, Sales & Inventory Reports (PDF/Excel/CSV), User Management, Credit Collections, Sale Cancellation Approvals, Audit Logs, and Backup API (`/api/Backup/*`). |
| **Staff** | `rommelronquillo2504` | **TO CONFIRM** | **TO CONFIRM** | POS Sales Module (`/Staff/Sales` for Retail, Printing, Photocopy, Lamination), own Staff Sales Report (`/Staff/StaffSalesReport`), own Transaction History & Details (`/Staff/TransactionHistory`, scoped to own `UserId`), and submitting Sale Cancellation Requests for Admin approval. |

---

## Items Marked `TO CONFIRM`

1. **Passwords:** Plaintext passwords are not stored in the repository (only BCrypt hashes exist in the database). Confirm the test passwords for `admin2` and `rommelronquillo2504`.
2. **Emails:** Confirm the registered email addresses for `admin2` and `rommelronquillo2504` in your database.
3. **Account Flags (`IsActive`, `IsMFARequired`, `MustChangePassword`):** Confirm these flags are set as expected in the `Users` table for both accounts before demoing.

---

## Suggested Demo Account Seed Script (Optional — Not Applied)

If you ever want automatic Development-only seeding in EF Core (without using real credentials), you can optionally add a helper called only when `app.Environment.IsDevelopment()`:

```csharp
// Example only — NOT added to the project yet.
// Run only in Development environments and never with real credentials.
public static async Task SeedDemoUsersAsync(ApplicationDBContext context)
{
    var demoUsers = new[]
    {
        new { Username = "admin2", Email = "CHANGE_ME_ADMIN_EMAIL", Role = "Admin", Password = "CHANGE_ME_ADMIN_PASS" },
        new { Username = "rommelronquillo2504", Email = "CHANGE_ME_STAFF_EMAIL", Role = "Staff", Password = "CHANGE_ME_STAFF_PASS" }
    };

    foreach (var demo in demoUsers)
    {
        if (!await context.Users.AnyAsync(u => u.username == demo.Username))
        {
            context.Users.Add(new User
            {
                username = demo.Username,
                user_email = demo.Email,
                password = BCrypt.Net.BCrypt.HashPassword(demo.Password),
                user_role = demo.Role,
                IsActive = true,
                IsMFARequired = false,
                MustChangePassword = false
            });
        }
    }

    await context.SaveChangesAsync();
}
```
