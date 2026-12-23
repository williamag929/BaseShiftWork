using System;

namespace ShiftWork.Api.Services
{
    public class LastAdminException : Exception
    {
        public LastAdminException() : base("This is the only administrator who can sign in. Give somebody else the Admin role first.") { }

        public object ToResponseBody() => new { code = "last_admin", message = Message };
    }
}
