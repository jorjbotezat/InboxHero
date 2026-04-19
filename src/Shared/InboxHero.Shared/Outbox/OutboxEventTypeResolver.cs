using System.Reflection;

using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Outbox;

public sealed class OutboxEventTypeResolver
{
    private readonly Dictionary<string, Type> _map = [];

    public void Register<TEvent>() where TEvent : class
    {
        var t = typeof(TEvent);

        if (!typeof(IRequest).IsAssignableFrom(t) && !typeof(INotification).IsAssignableFrom(t))
        {
            throw new InvalidOperationException($"Type {t.FullName} must implement IRequest or INotification.");
        }

        _map[t.Name] = t;
    }

    /// <summary>
    /// Scans the given assembly for concrete types that inherit from <see cref="DomainEvent"/>
    /// and implement <see cref="IRequest"/> or <see cref="INotification"/>, then registers them by name.
    /// </summary>
    public void RegisterFromAssembly(Assembly assembly)
    {
        var eventTypes = assembly.GetTypes()
            .Where(t => !t.IsAbstract
                && typeof(DomainEvent).IsAssignableFrom(t)
                && (typeof(IRequest).IsAssignableFrom(t) || typeof(INotification).IsAssignableFrom(t)));

        foreach (var type in eventTypes)
        {
            _map[type.Name] = type;
        }
    }

    public bool TryResolve(string typeName, out Type? type) =>
        _map.TryGetValue(typeName, out type);
}
