using System.Collections.Concurrent;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace BrainArena.Api.Auth;

/// <summary>ASP.NET Core owns key generation and rotation. Keep its XML in this process only.</summary>
internal sealed class InMemoryKeyRepository : IXmlRepository
{
    private readonly ConcurrentQueue<XElement> _keys = new();

    public IReadOnlyCollection<XElement> GetAllElements() =>
        _keys.Select(key => new XElement(key)).ToArray();

    public void StoreElement(XElement element, string friendlyName) =>
        _keys.Enqueue(new XElement(element));
}
