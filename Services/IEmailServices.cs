namespace PrintTrack.Services
{
    public interface IEmailServices
    {
        Task SendEmailAsync(string recipientEmail, string subject, string body);
    }
}
