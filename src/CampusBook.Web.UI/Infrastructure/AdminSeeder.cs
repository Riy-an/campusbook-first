using CampusBook.DataAccess;
using CampusBook.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CampusBook.Web.UI.Infrastructure;

public static class AdminSeeder
{
    public static async Task EnsureAdminUserAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeeder");

        try
        {
            // Check if any Admin user exists
            var existingAdmin = await dbContext.Users
                .Include(u => u.StudentProfile)
                .FirstOrDefaultAsync(u => u.RoleId == 2);

            if (existingAdmin == null)
            {
                var adminUser = new User
                {
                    FullName = "System Administrator",
                    StudentId = "ADMIN-001",
                    Email = "admin@gmail.com",
                    RoleId = 2, // Admin Role
                    IsEmailConfirmed = true,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    StudentProfile = new StudentProfile
                    {
                        Department = "Administration",
                        Batch = "STAFF",
                        UniversityEmail = "admin@gmail.com",
                        UpdatedAt = DateTime.UtcNow
                    }
                };

                adminUser.PasswordHash = passwordHasher.HashPassword(adminUser, "123456");

                // Assign to Admin Permission Group (GroupId = 2)
                adminUser.UserPermissions.Add(new UserPermission
                {
                    PermissionGroupId = 2,
                    IsGranted = true,
                    CreatedAt = DateTime.UtcNow
                });

                await dbContext.Users.AddAsync(adminUser);
                await dbContext.SaveChangesAsync();
                logger.LogInformation("Initial administrator account created: admin@gmail.com");
            }
            else if (string.Equals(existingAdmin.Email, "admin@campusbook.edu", StringComparison.OrdinalIgnoreCase))
            {
                existingAdmin.Email = "admin@gmail.com";
                existingAdmin.PasswordHash = passwordHasher.HashPassword(existingAdmin, "123456");
                if (existingAdmin.StudentProfile != null)
                {
                    existingAdmin.StudentProfile.UniversityEmail = "admin@gmail.com";
                    existingAdmin.StudentProfile.UpdatedAt = DateTime.UtcNow;
                }

                await dbContext.SaveChangesAsync();
                logger.LogInformation("Updated default administrator credentials to: admin@gmail.com");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error while seeding default administrator account");
        }
    }
}
