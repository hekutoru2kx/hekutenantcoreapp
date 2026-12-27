namespace Hekutenantcoreapp.Domain.Exceptions;

// Marks an exception whose Message was written (and translated) for the person using the app.
// Controllers show only these; any other exception becomes a generic translated message, so
// technical English text never reaches the screen.
public interface IUserMessageException;

public class UserMessageException : Exception, IUserMessageException
{
    public UserMessageException(string message) : base(message) { }
}
