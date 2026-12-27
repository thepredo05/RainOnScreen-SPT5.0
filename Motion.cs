using System;

namespace LluviaEnPantalla
{
    // Convierte el movimiento de la cabeza en un empuje sobre el agua del visor. Matemática pura.
    // El agua tiende a quedarse donde estaba: si giras a la derecha, las gotas se van a la izquierda.
    internal class Motion
    {
        public float PushX { get; private set; }    // positivo = hacia la derecha de la pantalla
        public float PushY { get; private set; }    // positivo = hacia arriba
        public float Gravity { get; private set; } = 1f;

        private float _yaw, _pitch, _yawRate, _pitchRate, _x, _y, _z, _vertical;
        private bool _started;

        public void Reset()
        {
            _started = false;
            PushX = PushY = 0f;
            Gravity = 1f;
        }

        // Ángulos en grados (yaw crece hacia la derecha, pitch hacia arriba) y posición en metros
        public void Update(float dt, float yaw, float pitch, float x, float y, float z, float strength)
        {
            if (dt <= 0f) return;
            if (!_started)
            {
                _started = true;
                _yawRate = _pitchRate = _vertical = 0f;
                Remember(yaw, pitch, x, y, z);
                return;
            }

            float turn = yaw - _yaw;
            if (turn > 180f) turn -= 360f;
            if (turn < -180f) turn += 360f;
            float yawRate = turn / dt, pitchRate = (pitch - _pitch) / dt;
            float dx = x - _x, dy = y - _y, dz = z - _z;
            bool jump = MathF.Abs(yawRate) > 2500f || MathF.Abs(pitchRate) > 2500f || dx * dx + dy * dy + dz * dz > 9f;
            Remember(yaw, pitch, x, y, z);
            if (jump)
            {
                // Cambio de cámara o teletransporte: no es un movimiento de la cabeza
                _yawRate = _pitchRate = _vertical = 0f;
                return;
            }

            // Suavizado, para que el resultado sea igual a cualquier velocidad de fotogramas
            float ease = 1f - MathF.Exp(-14f * dt);
            float yawBefore = _yawRate, pitchBefore = _pitchRate, verticalBefore = _vertical;
            _yawRate += (yawRate - _yawRate) * ease;
            _pitchRate += (pitchRate - _pitchRate) * ease;
            _vertical += (dy / dt - _vertical) * ease;
            float speed = MathF.Sqrt(dx * dx + dz * dz) / dt;

            float targetX = -_yawRate / 200f - (_yawRate - yawBefore) / dt / 5000f;
            float targetY = -_pitchRate / 200f - (_pitchRate - pitchBefore) / dt / 5000f
                - (_vertical - verticalBefore) / dt / 45f   // saltos y caídas
                + Math.Min(speed, 7f) * 0.02f;              // al correr, el aire frena el agua
            targetX = Math.Clamp(targetX * strength, -2f, 2f);
            targetY = Math.Clamp(targetY * strength, -2f, 2f);
            PushX += (targetX - PushX) * ease;
            PushY += (targetY - PushY) * ease;

            // Mirando al suelo o al cielo el visor queda tumbado y el agua resbala menos
            float tilt = Math.Max(MathF.Cos(pitch * MathF.PI / 180f), 0.12f);
            Gravity = 1f + (tilt - 1f) * Math.Min(strength, 1f);
        }

        private void Remember(float yaw, float pitch, float x, float y, float z)
        {
            _yaw = yaw; _pitch = pitch; _x = x; _y = y; _z = z;
        }
    }
}
