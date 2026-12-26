using UnityEngine;
using Yeeun.GasMask;
using Yeeun.Player;
using Yeeun.Sonar;

namespace DarkMaze.Mermaids
{
    [DisallowMultipleComponent, RequireComponent(typeof(MermaidEffects))]
    public sealed class MermaidAI : MonoBehaviour
    {
        public enum Mode { Idle, Patrol, Listen, Pursue, Search, Claw, Grab, Hold, Recover }

        [Header("Scene")]
        public MazePlayerController player;
        public Animator rig;
        [Tooltip("World positions on the same floor. Empty keeps the mermaid near her spawn.")]
        public Vector3[] patrol = System.Array.Empty<Vector3>();
        [Header("Movement")]
        [Min(.1f)] public float patrolSpeed = .82f;
        [Min(.1f)] public float pursuitSpeed = 1.95f;
        [Min(.1f)] public float listenSeconds = .47f;
        [Min(.5f)] public float searchSeconds = 4.5f;
        [Min(1)] public float memorySeconds = 14f;
        [Header("Contact")]
        [Min(.5f)] public float attackRange = 1.24f;
        [Min(1)] public int clawDamage = 25;
        [Min(1)] public int grabDamage = 15;
        [Min(.1f)] public float recoverySeconds = 1.05f;

        public Mode State { get; private set; }
        public Vector3 LastHeard { get; private set; }
        public int HeardCount { get; private set; }

        PlayerHealth health;
        PlayerImpactFeedback feedback;
        MermaidEffects effects;
        MermaidRoute route;
        Vector3 home, goal;
        int waypoint, strikeNoise;
        float elapsed, lastNoise, turn, travelTime, replanAt;
        bool plan, struck, grabNext;
        string pose;

        void Awake()
        {
            home = transform.position;
            if (!player)
                foreach (var candidate in FindObjectsByType<MazePlayerController>())
                    if (candidate.gameObject.scene == gameObject.scene) { player = candidate; break; }
            if (!player || !rig || !player.TryGetComponent(out health))
            {
                Debug.LogError("Mermaid requires an Animator and a MazePlayer with PlayerHealth.", this);
                enabled = false;
                return;
            }
            feedback = player.GetComponent<PlayerImpactFeedback>();
            route = new MermaidRoute(player.GetComponent<CharacterController>());
            effects = GetComponent<MermaidEffects>();
        }

        void OnEnable()
        {
            FootstepNoise.Emitted += Footstep;
            SonarDevice.NoiseEmitted += Pulse;
            Enter(Mode.Idle);
        }

        void OnDisable()
        {
            FootstepNoise.Emitted -= Footstep;
            SonarDevice.NoiseEmitted -= Pulse;
            if (rig) rig.speed = 1;
        }

        bool Playing => player && player.isActiveAndEnabled && health && !health.IsDead && Time.timeScale > 0;
        Vector3 Flat(Vector3 point) => new Vector3(point.x, home.y, point.z);
        Vector3 Offset => Flat(player.transform.position) - transform.position;
        void Footstep(MazePlayerController source, Vector3 point, float radius, bool running)
        {
            if (source == player) Hear(point, radius);
        }

        void Pulse(Vector3 point, float radius)
        {
            // This event carries no source. Only accept the emitter on this scene's player.
            if (player && (Flat(point) - Flat(player.transform.position)).sqrMagnitude < 1f)
                Hear(point, radius);
        }

        void Hear(Vector3 point, float radius)
        {
            if (!Playing || radius <= 0 || (point - transform.position).sqrMagnitude > radius * radius) return;
            LastHeard = Flat(point);
            lastNoise = Time.time;
            HeardCount++;
            switch (State)
            {
                case Mode.Idle:
                case Mode.Patrol:
                case Mode.Search:
                    Enter(Mode.Listen);
                    break;
                case Mode.Pursue:
                    Destination(LastHeard);
                    break;
                // Listen and committed attacks remember new sounds without resetting the timer.
            }
        }

        void Destination(Vector3 p)
        {
            goal = Flat(p);
            plan = true;
            travelTime = 0;
        }

        void Enter(Mode next)
        {
            State = next;
            elapsed = 0;
            switch (next)
            {
                case Mode.Patrol:
                    Destination(patrol.Length == 0 ? home : patrol[waypoint++ % patrol.Length]);
                    break;
                case Mode.Listen:
                    effects.Cue(MermaidEffects.Sound.Listen);
                    break;
                case Mode.Pursue:
                    Destination(LastHeard);
                    break;
                case Mode.Search:
                    turn = transform.eulerAngles.y;
                    break;
                case Mode.Claw:
                case Mode.Grab:
                    strikeNoise = HeardCount;
                    struck = false;
                    effects.Cue(MermaidEffects.Sound.Warning);
                    break;
                case Mode.Hold:
                    effects.Cue(MermaidEffects.Sound.Grip);
                    break;
            }
        }

        void Face(Vector3 delta, float dt)
        {
            if (delta.sqrMagnitude > .0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(delta), dt * 265);
        }

        bool InReach(float range, bool forwardOnly)
        {
            var d = Offset;
            return Mathf.Abs(player.transform.position.y - home.y) < .85f &&
                d.sqrMagnitude <= range * range &&
                (!forwardOnly || d.sqrMagnitude < .01f || Vector3.Dot(transform.forward, d.normalized) > .55f) &&
                route.Clear(transform.position, transform.position + d, .09f);
        }

        bool Move(float speed, float dt)
        {
            travelTime += dt;
            if ((goal - transform.position).sqrMagnitude < .025f || travelTime > 24f) return false;
            if (plan && Time.time < replanAt) return true;
            if (plan)
            {
                route.Plan(transform.position, goal);
                plan = false;
                replanAt = Time.time + .23f;
            }
            if (!route.Next(transform.position, goal, out var point))
            {
                // No route from a fresh search means the goal is unreachable.
                // A moving door can block a previously valid path.
                if (Time.time < replanAt) return false;
                plan = true;
                return true;
            }
            var delta = point - transform.position;
            Face(delta, dt);
            if (Vector3.Dot(transform.forward, delta.normalized) > .35f)
                transform.position = Vector3.MoveTowards(transform.position, point, speed * dt);
            return true;
        }

        void Damage(int amount)
        {
            if (feedback) feedback.Hit();
            effects.Cue(MermaidEffects.Sound.Hit);
            health.Damage(amount);
        }

        void Update()
        {
            if (!Playing) { rig.speed = 0; return; }
            float dt = Time.deltaTime;
            elapsed += dt;
            var before = transform.position;
            if ((State == Mode.Pursue || State == Mode.Search || State == Mode.Idle ||
                 State == Mode.Patrol || State == Mode.Listen) &&
                InReach(State == Mode.Pursue || State == Mode.Search ? attackRange : .72f, false))
            {
                Face(Offset, dt);
                if (InReach(attackRange, true)) Enter(grabNext ? Mode.Grab : Mode.Claw);
                Animate(false);
                return;
            }

            switch (State)
            {
                case Mode.Idle:
                    if (elapsed >= 1.8f) Enter(Mode.Patrol);
                    break;
                case Mode.Patrol:
                    if (!Move(patrolSpeed, dt)) Enter(Mode.Idle);
                    break;
                case Mode.Listen:
                    Face(LastHeard - transform.position, dt);
                    if (elapsed >= listenSeconds) Enter(Mode.Pursue);
                    break;
                case Mode.Pursue:
                    if (Time.time - lastNoise >= memorySeconds || !Move(pursuitSpeed, dt))
                        Enter(Mode.Search);
                    break;
                case Mode.Search:
                    transform.rotation = Quaternion.Euler(0, turn + 86f * Mathf.Sin(elapsed * 2.1f), 0);
                    if (elapsed >= searchSeconds) { grabNext = false; Enter(Mode.Patrol); }
                    break;
                case Mode.Claw:
                    // The right hand passes the target on frame 15 of the 30 fps FBX.
                    if (!struck && elapsed >= .50f)
                    {
                        struck = true;
                        grabNext = InReach(attackRange + .15f, true);
                        if (grabNext) Damage(clawDamage);
                    }
                    if (elapsed >= 1.2f) Enter(Mode.Recover);
                    break;
                case Mode.Grab:
                    if (elapsed >= .60f && !struck)
                    {
                        struck = true;
                        grabNext = false;
                        if (!InReach(attackRange + .1f, true)) Enter(Mode.Recover);
                    }
                    if (elapsed >= 1f) Enter(InReach(attackRange + .1f, true) ? Mode.Hold : Mode.Recover);
                    break;
                case Mode.Hold:
                    // Retreat breaks the grip. Never take control away from the player or pause menu.
                    if (!InReach(attackRange + .18f, true)) Enter(Mode.Recover);
                    else if (elapsed >= 1.5f) { Damage(grabDamage); Enter(Mode.Recover); }
                    else if (elapsed >= .65f && struck) { struck = false; Damage(grabDamage); }
                    break;
                case Mode.Recover:
                    if (elapsed >= recoverySeconds)
                        Enter(HeardCount != strikeNoise ? Mode.Pursue : Mode.Search);
                    break;
            }
            bool moving = (transform.position - before).sqrMagnitude > 0;
            Animate(moving);
            if (moving) effects.Crawl(Vector3.Distance(before, transform.position));
        }

        void Animate(bool moving)
        {
            string next = State switch
            {
                Mode.Claw => "AttackClaw",
                Mode.Grab => "GrabStart",
                Mode.Hold => "GrabHang",
                _ => moving ? "Crawl" : "Idle"
            };
            rig.speed = moving ? (State == Mode.Pursue ? 1.65f : .92f) : 1f;
            if (pose == next) return;
            pose = next;
            rig.CrossFadeInFixedTime("Base Layer." + pose, .10f, 0, 0);
        }
    }
}
