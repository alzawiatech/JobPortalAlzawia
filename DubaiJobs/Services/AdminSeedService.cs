using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DubaiJobs.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DubaiJobs.Services
{
    // TEMPORARY helper. It only touches the one admin account below.
    // The login page signs in with the EMAIL typed in the Email box, so the
    // user name of this account must be the same as its email.
    // After you can sign in: delete this file and its line in Startup.cs.
    public class AdminSeedService : IHostedService
    {
        private const string Email = "aflah.marakkatil@alzawiatech.com";
        private const string UserName = Email;          // must equal the email for the login page
        private const string OldUserName = "AdminAflah"; // earlier version of this account
        private const string Password = "AdminAflah@123";
        private const string RoleName = "Admin";

        private readonly IServiceProvider _services;
        private readonly ILogger<AdminSeedService> _logger;

        public AdminSeedService(IServiceProvider services, ILogger<AdminSeedService> logger)
        {
            _services = services;
            _logger = logger;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var scope = _services.CreateScope();
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

                if (!await roles.RoleExistsAsync(RoleName))
                {
                    await roles.CreateAsync(new IdentityRole(RoleName));
                }

                var admin = await users.FindByEmailAsync(Email)
                            ?? await users.FindByNameAsync(OldUserName);

                if (admin == null)
                {
                    admin = new ApplicationUser
                    {
                        UserName = UserName,
                        Email = Email,
                        EmailConfirmed = true
                    };

                    var created = await users.CreateAsync(admin, Password);

                    if (!created.Succeeded)
                    {
                        _logger.LogError("Admin seed: could not create user: {Errors}",
                            string.Join("; ", created.Errors.Select(e => e.Description)));
                        return;
                    }

                    _logger.LogInformation("Admin seed: created user {User}.", UserName);
                }
                else
                {
                    // Login uses the email as the user name, so fix the old "AdminAflah" name.
                    if (!string.Equals(admin.UserName, UserName, StringComparison.OrdinalIgnoreCase))
                    {
                        var rename = await users.SetUserNameAsync(admin, UserName);
                        _logger.LogInformation("Admin seed: user name set to email. Succeeded={Ok}", rename.Succeeded);
                    }

                    if (!string.Equals(admin.Email, Email, StringComparison.OrdinalIgnoreCase))
                    {
                        await users.SetEmailAsync(admin, Email);
                    }

                    if (!admin.EmailConfirmed)
                    {
                        var token = await users.GenerateEmailConfirmationTokenAsync(admin);
                        await users.ConfirmEmailAsync(admin, token);
                    }

                    if (!await users.CheckPasswordAsync(admin, Password))
                    {
                        var resetToken = await users.GeneratePasswordResetTokenAsync(admin);
                        var reset = await users.ResetPasswordAsync(admin, resetToken, Password);

                        if (reset.Succeeded)
                            _logger.LogInformation("Admin seed: password was reset.");
                        else
                            _logger.LogError("Admin seed: password reset failed: {Errors}",
                                string.Join("; ", reset.Errors.Select(e => e.Description)));
                    }

                    await users.SetLockoutEndDateAsync(admin, null);
                    await users.ResetAccessFailedCountAsync(admin);
                }

                if (!await users.IsInRoleAsync(admin, RoleName))
                {
                    await users.AddToRoleAsync(admin, RoleName);
                    _logger.LogInformation("Admin seed: added admin to role {Role}.", RoleName);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Admin seed failed. The website will continue to start normally.");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
