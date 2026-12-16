using System;
using System.Collections.Generic;
using System.Net;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Logging.Extensions;
using WOTRMultiplayer.Networking.Abstractions;
using WOTRMultiplayer.Networking.Abstractions.ExternalConnections;
using WOTRMultiplayer.Networking.Abstractions.TCP;
using WOTRMultiplayer.Networking.Channels;
using WOTRMultiplayer.Networking.Configuration;
using WOTRMultiplayer.Networking.Consuming;
using WOTRMultiplayer.Networking.Messages;

namespace WOTRMultiplayer.Networking
{
    public class NetworkHostConnection : NetworkConnectionBase, INetworkHostConnection
    {
        private readonly INetworkServer _networkServer;
        // These two views of the same registration must change together. Never
        // enter the actor or call a transport while holding the registration lock.
        private readonly object _registrations = new();
        private int _nextClientId;
        private int _resets;
        private readonly Dictionary<long, ClientConnection> _playerToClient = [];
        private readonly Dictionary<(NetworkChannelType Channel, long Client), long> _clientToPlayer = [];

        public Action<long> OnPlayerDisconnected { get; set; }

        public Action<long> OnPlayerConnected { get; set; }

        public Action<EndPoint> OnLocalServerStarted { get; set; }

        public Action<NetworkError> OnError { get; set; }

        public Action<bool?, string> OnExternalConnectivityUpdated { get; set; }

        public NetworkHostConnection(
            ILogger<NetworkHostConnection> logger,
            IMessageConsumer messageConsumer,
            INetworkServer networkServer,
            IExternalConnectionService externalConnectionService)
            : base(logger, messageConsumer, networkServer, externalConnectionService)
        {
            _networkServer = networkServer;

            SetupEventHandlers();
        }

        public void EnableExternalConnections(ExternalServerConfiguration externalServerConfiguration)
        {
            ExternalConnectionService.ConnectAsync(externalServerConfiguration);
            OnExternalConnectivityUpdated?.Invoke(null, null);
        }

        public void HostTcpServer(NetworkServerConfiguration serverConfiguration)
        {
            _networkServer.Start(serverConfiguration);
        }

        public override void Reset()
        {
            lock (_registrations)
            {
                _resets++;
                _nextClientId = 0;
                _playerToClient.Clear();
                _clientToPlayer.Clear();
            }
            try
            {
                base.Reset();
                _networkServer.Reset();
            }
            finally
            {
                lock (_registrations)
                    _resets--;
            }
        }

        public void Send(long playerId, object message)
        {
            if (!TryGetChannelInfo(playerId, out var channel, out var clientId))
            {
                Logger.LogError("Unable to send because target player is not registered correctly. PlayerId={PlayerId}. MessageType={MessageType}", playerId, message?.GetType().Name);
                return;
            }

            Logger.LogObject(LogLevel.Information, "Sending {MessageType}.", message);

            switch (channel)
            {
                case NetworkChannelType.TCP:
                    _networkServer.Send(clientId.Value, message);
                    break;
                case NetworkChannelType.P2P:
                    ExternalConnectionService.Send(clientId.Value, message);
                    break;
                default:
                    Logger.LogError("Unable to send to unknown channel type. ChannelType={ChannelType}", channel);
                    break;
            }
        }

        public void BroadcastExcept(long playerId, object message)
        {
            if (!TryGetChannelInfo(playerId, out var channel, out var clientId))
            {
                // player is already disconnected, it is safe to make global broadcast
                Logger.LogWarning("Trying to broadcast with not registered excluded player. PlayerId={PlayerId}", playerId);
                channel = null;
                clientId = int.MinValue; // doesn't really matter
            }

            Logger.LogObject(LogLevel.Information, "Sending {MessageType} to all EXCEPT Player={PlayerId}.", message, clientId);

            BroadcastExcept(channel, clientId.Value, message);
        }

        private void BroadcastExcept(NetworkChannelType? channel, long clientId, object message)
        {
            switch (channel)
            {
                case NetworkChannelType.TCP:
                    _networkServer.BroadcastExcept(clientId, message);
                    ExternalConnectionService.Broadcast(message);
                    break;
                case NetworkChannelType.P2P:
                    _networkServer.Broadcast(message);
                    ExternalConnectionService.BroadcastExcept(clientId, message);
                    break;
                case null:
                    _networkServer.Broadcast(message);
                    ExternalConnectionService.Broadcast(message);
                    break;
                default:
                    Logger.LogError("Unable to broadcast to unknown channel type. ChannelType={ChannelType}", channel);
                    break;
            }
        }

        protected override void OnMessageReceived(NetworkMessageMetadata networkMessageMetadata)
        {
            lock (_registrations)
            {
                if (_resets != 0 || !_clientToPlayer.TryGetValue(
                    (networkMessageMetadata.ChannelType, networkMessageMetadata.ClientId), out var playerId))
                    return;
                networkMessageMetadata.PlayerId = playerId;
            }

            if (networkMessageMetadata.Message is IForwardableMessage)
            {
                try
                {
                    BroadcastExcept(networkMessageMetadata.ChannelType, networkMessageMetadata.ClientId, networkMessageMetadata.Message);
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex, "Error while forwarding message. ChannelType={ChannelType}, ClientId={ClientId}, MessageType={MessageType}", networkMessageMetadata.ChannelType, networkMessageMetadata.ClientId, networkMessageMetadata.Message.GetType().Name);
                }
            }

            base.OnMessageReceived(networkMessageMetadata);
        }

        private void SetupEventHandlers()
        {
            _networkServer.OnServerStarted = endpoint => OnLocalServerStarted?.Invoke(endpoint);

            _networkServer.OnClientConnected = clientId => OnClientConnected(NetworkChannelType.TCP, clientId);
            _networkServer.OnClientDisconnected = clientId => OnClientDisconnected(NetworkChannelType.TCP, clientId);

            ExternalConnectionService.OnPeerConnected = (clientId, _) => OnClientConnected(NetworkChannelType.P2P, clientId);
            ExternalConnectionService.OnPeerDisconnected = (clientId, _, _) => OnClientDisconnected(NetworkChannelType.P2P, clientId);

            ExternalConnectionService.OnConnected = OnConnected;
            ExternalConnectionService.OnError = OnExternalConnectionError;
            ExternalConnectionService.OnGameCodeChanged = OnGameCodeChanged;
        }

        private void OnGameCodeChanged(string code)
        {
            OnExternalConnectivityUpdated?.Invoke(true, code);
        }

        private void OnExternalConnectionError(NetworkError networkError)
        {
            OnExternalConnectivityUpdated?.Invoke(false, null);
            OnError?.Invoke(networkError);
        }

        private void OnConnected()
        {
            OnExternalConnectivityUpdated?.Invoke(true, null);
        }

        private bool TryGetChannelInfo(long playerId, out NetworkChannelType? channel, out long? clientId)
        {
            ClientConnection connection;
            lock (_registrations)
                _playerToClient.TryGetValue(playerId, out connection);
            if (connection == null)
            {
                channel = default;
                clientId = default;
                return false;
            }

            channel = connection.ChannelType;
            clientId = connection.ClientId;
            return true;
        }

        private void OnClientDisconnected(NetworkChannelType channelType, long clientId)
        {
            long playerId;
            lock (_registrations)
            {
                var key = (channelType, clientId);
                if (!_clientToPlayer.TryGetValue(key, out playerId))
                    return;
                _clientToPlayer.Remove(key);
                _playerToClient.Remove(playerId);
            }

            Logger.LogInformation("Player has been disconnected. Channel={Channel}, ChannelClientId={ChannelClientId}, PlayerId={PlayerId}", channelType, clientId, playerId);
            OnPlayerDisconnected?.Invoke(playerId);
        }

        private void OnClientConnected(NetworkChannelType channelType, long clientId)
        {
            long playerId;
            lock (_registrations)
            {
                var key = (channelType, clientId);
                if (_resets != 0 || _clientToPlayer.ContainsKey(key))
                    return;
                playerId = ++_nextClientId;
                _playerToClient.Add(playerId, new ClientConnection { ChannelType = channelType, ClientId = clientId });
                _clientToPlayer.Add(key, playerId);
            }

            Logger.LogInformation("Player Id has been assigned. Channel={Channel}, ChannelClientId={ChannelClientId}, PlayerId={PlayerId}", channelType, clientId, playerId);

            OnPlayerConnected?.Invoke(playerId);
        }

        private class ClientConnection
        {
            public long ClientId { get; set; }

            public NetworkChannelType ChannelType { get; set; }
        }
    }
}
