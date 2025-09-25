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

    public bool TryResolve(string typeName, out Type? type) =>
        _map.TryGetValue(typeName, out type);
}
