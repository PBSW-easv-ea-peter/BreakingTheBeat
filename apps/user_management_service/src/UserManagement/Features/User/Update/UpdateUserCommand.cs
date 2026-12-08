using MediatR;

namespace UserManagement.Features.User.Update
{
    public record UpdateUserCommand(Guid Id, string Email, string UserName, string Role) : IRequest;
}