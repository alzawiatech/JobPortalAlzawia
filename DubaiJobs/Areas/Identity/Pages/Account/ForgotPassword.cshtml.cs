
// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#nullable disable

using System;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using DubaiJobs.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace DubaiJobs.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class ForgotPasswordModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailSender _emailSender;

        public ForgotPasswordModel(
            UserManager<ApplicationUser> userManager,
            IEmailSender emailSender)
        {
            _userManager = userManager;
            _emailSender = emailSender;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public class InputModel
        {
            [Required]
            [EmailAddress]
            public string Email { get; set; }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
            {
                return Page();
            }

            var user = await _userManager.FindByEmailAsync(Input.Email);

            if (user == null ||
                !(await _userManager.IsEmailConfirmedAsync(user)))
            {
                // Do not reveal whether an account exists.
                return RedirectToPage("./ForgotPasswordConfirmation");
            }

            // Generate the password reset token.
            var code = await _userManager.GeneratePasswordResetTokenAsync(user);

            code = WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(code));

            // Generate the reset URL.
            var callbackUrl = Url.Page(
                "/Account/ResetPassword",
                pageHandler: null,
                values: new
                {
                    area = "Identity",
                    code
                },
                protocol: Request.Scheme);

            var safeCallbackUrl =
                HtmlEncoder.Default.Encode(callbackUrl);

            // Professional DubaiJobs password reset email.
            var emailBody = $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>Reset Your DubaiJobs Password</title>
</head>

<body style=""
    margin:0;
    padding:0;
    background-color:#f3f6fb;
    font-family:Arial,Helvetica,sans-serif;
    color:#25344a;"">

    <table role=""presentation""
           width=""100%""
           cellpadding=""0""
           cellspacing=""0""
           border=""0""
           style=""background-color:#f3f6fb;padding:35px 12px;"">

        <tr>
            <td align=""center"">

                <table role=""presentation""
                       width=""100%""
                       cellpadding=""0""
                       cellspacing=""0""
                       border=""0""
                       style=""
                       max-width:580px;
                       background-color:#ffffff;
                       border-radius:16px;
                       overflow:hidden;
                       border:1px solid #e6ebf2;"">

                    <!-- Header -->
                    <tr>
                        <td align=""center""
                            style=""
                            background-color:#173d7a;
                            padding:30px 25px;"">

                            <div style=""
                                color:#ffffff;
                                font-size:27px;
                                font-weight:bold;
                                letter-spacing:0.5px;"">
                                DubaiJobs
                            </div>

                            <p style=""
                                color:#dce8fa;
                                font-size:13px;
                                margin:9px 0 0;"">
                                Your next career opportunity starts here
                            </p>

                        </td>
                    </tr>

                    <!-- Main content -->
                    <tr>
                        <td style=""padding:38px 32px 25px;"">

                            <div style=""
                                width:64px;
                                height:64px;
                                line-height:64px;
                                margin:0 auto 22px;
                                text-align:center;
                                background-color:#edf4ff;
                                border-radius:50%;
                                color:#2457a6;
                                font-size:30px;"">
                                &#128274;
                            </div>

                            <h1 style=""
                                color:#172b4d;
                                font-size:25px;
                                line-height:1.3;
                                text-align:center;
                                margin:0 0 18px;"">
                                Reset Your Password
                            </h1>

                            <p style=""
                                color:#52627a;
                                font-size:15px;
                                line-height:1.8;
                                margin:0 0 16px;"">
                                Hello,
                            </p>

                            <p style=""
                                color:#52627a;
                                font-size:15px;
                                line-height:1.8;
                                margin:0 0 18px;"">
                                We received a request to reset the password
                                for your DubaiJobs account.
                                No worries — you can create a new password
                                by clicking the button below.
                            </p>

                            <!-- Reset button -->
                            <table role=""presentation""
                                   width=""100%""
                                   cellpadding=""0""
                                   cellspacing=""0""
                                   border=""0""
                                   style=""margin:28px 0;"">

                                <tr>
                                    <td align=""center"">

                                        <a href=""{safeCallbackUrl}""
                                           style=""
                                           display:inline-block;
                                           background-color:#2457a6;
                                           background-image:linear-gradient(135deg,#2457a6,#173d7a);
                                           color:#ffffff;
                                           text-decoration:none;
                                           font-size:15px;
                                           font-weight:bold;
                                           padding:16px 34px;
                                           border-radius:9px;"">
                                            Reset My Password
                                        </a>

                                    </td>
                                </tr>

                            </table>

                            <p style=""
                                color:#52627a;
                                font-size:14px;
                                line-height:1.8;
                                margin:0 0 12px;"">
                                If the button does not work, copy and paste
                                the following link into your browser:
                            </p>

                            <p style=""
                                background-color:#f3f6fb;
                                border:1px solid #e4eaf2;
                                border-radius:8px;
                                padding:13px;
                                font-size:12px;
                                line-height:1.7;
                                word-break:break-all;
                                margin:0 0 22px;"">

                                <a href=""{safeCallbackUrl}""
                                   style=""color:#2457a6;text-decoration:underline;"">
                                    {safeCallbackUrl}
                                </a>

                            </p>

                            <!-- Security notice -->
                            <table role=""presentation""
                                   width=""100%""
                                   cellpadding=""0""
                                   cellspacing=""0""
                                   border=""0""
                                   style=""
                                   background-color:#f3f7fd;
                                   border:1px solid #e3ebf7;
                                   border-radius:9px;"">

                                <tr>
                                    <td style=""
                                        padding:15px;
                                        color:#52627a;
                                        font-size:13px;
                                        line-height:1.7;"">

                                        <strong style=""color:#2457a6;"">
                                            Security Notice
                                        </strong>
                                        <br>

                                        If you did not request a password
                                        reset, you can safely ignore this email.
                                        Your existing password will remain unchanged.

                                    </td>
                                </tr>

                            </table>

                        </td>
                    </tr>

                    <!-- Footer -->
                    <tr>
                        <td align=""center""
                            style=""
                            background-color:#f8fafd;
                            border-top:1px solid #edf0f5;
                            padding:23px 20px;"">

                            <p style=""
                                color:#52627a;
                                font-size:13px;
                                line-height:1.6;
                                margin:0 0 7px;"">
                                Thank you for choosing DubaiJobs.
                            </p>

                            <p style=""
                                color:#8995a6;
                                font-size:12px;
                                margin:0;"">
                                This is an automated email.
                                Please do not reply to this message.
                            </p>

                            <p style=""
                                color:#8995a6;
                                font-size:11px;
                                margin:13px 0 0;"">
                                &copy; {DateTime.UtcNow.Year} DubaiJobs.
                                All rights reserved.
                            </p>

                        </td>
                    </tr>

                </table>

            </td>
        </tr>

    </table>

</body>
</html>";

            await _emailSender.SendEmailAsync(
                Input.Email,
                "Reset Your DubaiJobs Password",
                emailBody);

            return RedirectToPage("./ForgotPasswordConfirmation");
        }
    }
}
