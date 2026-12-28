namespace Hekutenantcoreapp.Application.Interfaces;

public interface IUnitOfWork
{
    // Everything `work` saves is kept together, or not at all if it throws.
    Task<T> InTransactionAsync<T>(Func<Task<T>> work);
}
