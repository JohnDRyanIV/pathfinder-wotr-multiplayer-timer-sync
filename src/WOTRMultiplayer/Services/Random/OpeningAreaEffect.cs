using System;
using WOTRMultiplayer.Entities.AreaEffects;

namespace WOTRMultiplayer.Services.Random
{
    // HandleRound runs the action list synchronously. Never change the actor's live seeds
    // or flow this context into queued work on another thread.
    internal sealed class OpeningAreaEffect : IDisposable
    {
        [ThreadStatic] private static SeededContext _current;
        private readonly SeededContext _previous = _current;

        public static SeededContext Current => _current;

        public OpeningAreaEffect(NetworkAreaEffect effect)
        {
            _current = effect.OpeningSeedId == null ? null : new SeededContext
            {
                Id = $"OpeningAreaEffect:{effect.Id}:{effect.OpeningSeedId}",
                Lifetime = IdentifierLifetime.Area
            };
        }

        public void Dispose() => _current = _previous;
    }
}
