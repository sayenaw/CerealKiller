using Godot;
using System;

namespace Gameplay.Multiplayer
{
    public partial class MultiplayerLobbyUI : Control
    {
        private SimpleNetworkManager _networkManager;
        
        public override void _Ready()
        {
            _networkManager = GetNode<SimpleNetworkManager>("../../NetworkManager");
            
            var hostBtn = GetNode<Button>("VBoxContainer/HostButton");
            var joinBtn = GetNode<Button>("VBoxContainer/JoinButton");
            
            hostBtn.Pressed += () => {
                _networkManager.HostGame();
                Hide();
            };
            
            joinBtn.Pressed += () => {
                _networkManager.JoinGame();
                Hide();
            };
        }
    }
}
