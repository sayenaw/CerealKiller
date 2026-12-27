using Godot;
using System;

namespace Gameplay.Multiplayer
{
    public partial class SimpleNetworkManager : Node
    {
        [Export] public int Port = 7777;
        [Export] public string Address = "127.0.0.1";
        
        [Export] public PackedScene PlayerScene;
        [Export] public Node3D SpawnPoints;

        private ENetMultiplayerPeer _peer;

        public override void _Ready()
        {
            var args = OS.GetCmdlineArgs();
            if (Array.IndexOf(args, "--server") >= 0)
            {
                HostGame();
            }
        }

        public void HostGame()
        {
            _peer = new ENetMultiplayerPeer();
            var error = _peer.CreateServer(Port);
            
            if (error != Error.Ok)
            {
                GD.PrintErr("Failed to start server!");
                return;
            }

            Multiplayer.MultiplayerPeer = _peer;
            Multiplayer.PeerConnected += OnPeerConnected;
            Multiplayer.PeerDisconnected += OnPeerDisconnected;

            GD.Print($"Server started on port {Port}.");
            
            SpawnPlayer(1);
        }

        public void JoinGame()
        {
            _peer = new ENetMultiplayerPeer();
            var error = _peer.CreateClient(Address, Port);
            
            if (error != Error.Ok)
            {
                GD.PrintErr("Failed to join game!");
                return;
            }

            Multiplayer.MultiplayerPeer = _peer;
            GD.Print($"Joined game at {Address}:{Port}.");
        }

        private void OnPeerConnected(long id)
        {
            GD.Print($"Player {id} connected.");
            SpawnPlayer((int)id);
        }

        private void OnPeerDisconnected(long id)
        {
            GD.Print($"Player {id} disconnected.");
            var player = GetTree().Root.GetNodeOrNull($"TestArena/Players/{id}");
            player?.QueueFree();
        }

        private void SpawnPlayer(int id)
        {
            if (PlayerScene == null) return;

            var player = PlayerScene.Instantiate<Node3D>();
            player.Name = id.ToString();
            
            player.SetMultiplayerAuthority(id);

            var playersNode = GetTree().Root.GetNodeOrNull("TestArena/Players");
            if (playersNode != null)
            {
                playersNode.AddChild(player);
            }
            else
            {
                var arena = GetTree().Root.GetNodeOrNull("TestArena");
                if (arena != null) arena.AddChild(player);
            }

            if (SpawnPoints != null && SpawnPoints.GetChildCount() > 0)
            {
                int index = (id - 1) % SpawnPoints.GetChildCount();
                player.GlobalPosition = ((Node3D)SpawnPoints.GetChild(index)).GlobalPosition;
            }
            else
            {
                player.GlobalPosition = new Vector3(id * 2, 2, 0);
            }
        }
    }
}
