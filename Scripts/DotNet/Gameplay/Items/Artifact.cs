using Godot;
using System;

namespace Gameplay.Items
{
    public partial class Artifact : RigidBody3D
    {
        public override void _Ready()
        {
            AddToGroup("Cereal");
        }
    }
}