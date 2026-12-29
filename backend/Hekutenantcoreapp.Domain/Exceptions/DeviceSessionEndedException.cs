namespace Hekutenantcoreapp.Domain.Exceptions;

// The phone has to sign in again. The API answers 401.
public class DeviceSessionEndedException(string message) : UserMessageException(message);
