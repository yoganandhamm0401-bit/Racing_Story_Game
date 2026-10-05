#if PHOTON_UNITY_NETWORKING
using Photon.Pun;
using Photon.Realtime;
using RacingStory.Cars;
using RacingStory.Circuit;
using UnityEngine;

namespace RacingStory.Multiplayer
{
    // Network sync for one player car (Photon PUN 2).
    // Owner: runs the full WheelCollider physics and sends state ~20x/s.
    // Everyone else: the car is kinematic; position/rotation are predicted from the last
    // state + velocity * network lag and smoothed, and the telemetry (steer, gear, rpm, drift,
    // lights...) drives the wheels, cockpit, smoke, skid marks and engine sound.
    [RequireComponent(typeof(PhotonView))]
    public class CarNetworkSync : MonoBehaviourPun, IPunObservable, IPunInstantiateMagicCallback
    {
        [Tooltip("Higher = snappier, lower = smoother remote cars.")]
        public float positionSmoothing = 12f;
        public float rotationSmoothing = 12f;
        public float snapDistance = 12f;              // teleport instead of sliding if this far off

        CarPhysicsController car;
        CarLights lights;
        Rigidbody rb;
        PlayerNameTag nameTag;

        Vector3 netPos, netVel, netAngVel;
        Quaternion netRot = Quaternion.identity;
        double netTime;
        bool hasState;

        public Player Owner => photonView.Owner;
        public CarPhysicsController Car => car;

        RaceParticipant participant;
        RaceParticipant Participant
        {
            get
            {
                if (participant == null && RaceManager.Instance != null) participant = GetComponent<RaceParticipant>();
                return participant;
            }
        }

        void Awake()
        {
            car = GetComponent<CarPhysicsController>();
            lights = GetComponent<CarLights>();
            rb = GetComponent<Rigidbody>();
        }

        public void OnPhotonInstantiate(PhotonMessageInfo info)
        {
            var owner = photonView.Owner;
            int slot = owner != null && owner.CustomProperties.TryGetValue(MultiplayerManager.SlotKey, out var s) ? (int)s : 0;
            gameObject.name = owner != null ? owner.NickName : "Player";      // shown on leaderboard / results
            if (!photonView.IsMine)
            {
                car.SetRemote(true);
                netPos = transform.position;
                netRot = transform.rotation;
                // other players' cars: no input, no audio listener fights, quieter engines
                var audio = GetComponent<CarEngineAudio>();
                if (audio != null) audio.volume *= 0.6f;
            }
            if (!photonView.IsMine || MultiplayerManager.ShowOwnNameTag)
                nameTag = PlayerNameTag.Create(transform, owner != null ? owner.NickName : "Player", PlayerNameTag.ColorFor(slot));
            MultiplayerManager.Instance?.OnCarSpawned(this);
            ApplySlot();
        }

        /// The owner's grid slot = team colour and race grid position.
        public void ApplySlot()
        {
            var owner = photonView.Owner;
            if (owner == null || !owner.CustomProperties.TryGetValue(MultiplayerManager.SlotKey, out var s)) return;
            int slot = (int)s;
            if (nameTag != null) nameTag.SetName(owner.NickName, PlayerNameTag.ColorFor(slot));
            var p = Participant;
            if (p == null && RaceManager.Instance != null) p = RaceManager.Instance.Register(car);
            if (p != null) p.teamIndex = slot;
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(rb.position);
                stream.SendNext(rb.rotation);
                stream.SendNext(rb.velocity);
                stream.SendNext(rb.angularVelocity);
                stream.SendNext(car.SteerAngle);
                stream.SendNext((byte)Mathf.Clamp(Mathf.RoundToInt(car.ThrottleInput * 255f), 0, 255));
                stream.SendNext((byte)Mathf.Clamp(Mathf.RoundToInt(car.BrakeInput * 255f), 0, 255));
                stream.SendNext((byte)(car.Gear + 1));          // Photon has no sbyte: R=-1 -> 0
                stream.SendNext((short)car.EngineRpm);
                stream.SendNext((byte)Mathf.RoundToInt(car.DriftAmount * 255f));
                stream.SendNext(car.SlipAngleDeg);
                stream.SendNext(car.MaxSlip);
                byte flags = 0;
                if (car.Handbrake) flags |= 1;
                if (lights != null && lights.headlightsOn) flags |= 2;
                stream.SendNext(flags);
                stream.SendNext((byte)(lights != null ? (int)lights.indicator : 0));
                // race state (owner-authoritative): laps, checkpoint, finish
                var p = Participant;
                stream.SendNext((short)(p != null ? RaceManager.Instance.RaceId : 0));
                byte rf = 0;
                if (p != null && p.InRace) rf |= 1;
                if (p != null && p.LapValid) rf |= 2;
                if (p != null && p.Finished) rf |= 4;
                stream.SendNext(rf);
                stream.SendNext((byte)(p != null ? p.LapsCompleted : 0));
                stream.SendNext((byte)(p != null ? p.NextCheckpoint : 0));
                stream.SendNext(p != null ? p.TotalRaceTime : 0f);
                stream.SendNext(p != null ? p.BestLapTime : 0f);
                stream.SendNext(p != null ? p.LastLapTime : 0f);
            }
            else
            {
                netPos = (Vector3)stream.ReceiveNext();
                netRot = (Quaternion)stream.ReceiveNext();
                netVel = (Vector3)stream.ReceiveNext();
                netAngVel = (Vector3)stream.ReceiveNext();
                float steer = (float)stream.ReceiveNext();
                float throttle = (byte)stream.ReceiveNext() / 255f;
                float brake = (byte)stream.ReceiveNext() / 255f;
                int gear = (byte)stream.ReceiveNext() - 1;
                float rpm = (short)stream.ReceiveNext();
                float drift = (byte)stream.ReceiveNext() / 255f;
                float slipAngle = (float)stream.ReceiveNext();
                float maxSlip = (float)stream.ReceiveNext();
                byte flags = (byte)stream.ReceiveNext();
                byte indicator = (byte)stream.ReceiveNext();
                netTime = info.SentServerTime;

                if (!hasState)
                {
                    rb.position = netPos; rb.rotation = netRot;
                    transform.SetPositionAndRotation(netPos, netRot);
                    hasState = true;
                }
                car.ApplyRemoteTelemetry(netVel, steer, throttle, brake, (flags & 1) != 0, gear, rpm, drift, slipAngle, maxSlip);
                if (lights != null)
                {
                    lights.headlightsOn = (flags & 2) != 0;
                    lights.indicator = (CarLights.Indicator)indicator;
                }
                int raceId = (short)stream.ReceiveNext();
                byte rf = (byte)stream.ReceiveNext();
                int laps = (byte)stream.ReceiveNext();
                int nextCp = (byte)stream.ReceiveNext();
                float total = (float)stream.ReceiveNext();
                float best = (float)stream.ReceiveNext();
                float last = (float)stream.ReceiveNext();
                Participant?.ApplyNetworkState(raceId, (rf & 1) != 0, laps, nextCp, (rf & 2) != 0, (rf & 4) != 0, total, best, last);
            }
        }

        void FixedUpdate()
        {
            if (photonView.IsMine || !hasState) return;
            // predict where the owner's car is *now*: last state advanced by the network lag
            float lag = Mathf.Clamp((float)(PhotonNetwork.Time - netTime), 0f, 0.5f);
            Vector3 predicted = netPos + netVel * lag;
            Quaternion predictedRot = netAngVel.sqrMagnitude > 1e-6f
                ? Quaternion.AngleAxis(netAngVel.magnitude * Mathf.Rad2Deg * lag, netAngVel.normalized) * netRot
                : netRot;
            float dt = Time.fixedDeltaTime;

            Vector3 pos = (rb.position - predicted).sqrMagnitude > snapDistance * snapDistance
                ? predicted
                : Vector3.Lerp(rb.position, predicted, 1f - Mathf.Exp(-positionSmoothing * dt));
            Quaternion rot = Quaternion.Slerp(rb.rotation, predictedRot, 1f - Mathf.Exp(-rotationSmoothing * dt));
            rb.MovePosition(pos);
            rb.MoveRotation(rot);
        }

        void OnDestroy()
        {
            if (nameTag != null) Destroy(nameTag.gameObject);
            MultiplayerManager.Instance?.OnCarRemoved(this);
        }
    }
}
#endif
