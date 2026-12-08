namespace UserManagementService.Contracts;

public class ResetPasswordRequest
{
    public string NewPassword { get; set; } = string.Empty;
}