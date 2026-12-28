using Hekutenantcoreapp.Application.Interfaces;

namespace Hekutenantcoreapp.Tests.Services;

public class PassThroughUnitOfWork : IUnitOfWork
{
    public Task<T> InTransactionAsync<T>(Func<Task<T>> work) => work();
}
