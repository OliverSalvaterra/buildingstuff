// Fingertip and pointing data from Unity XR Hands (OpenXR hand tracking). The real hands are visible through
// passthrough, so no hand meshes are drawn; we only need joint poses.
using System.Collections.Generic;
using UnityEngine;
#if SOLARPUNK_XRHANDS
using UnityEngine.XR.Hands;
#endif

namespace SolarpunkAR
{
    public struct HandState
    {
        public bool tracked;
        public Vector3 indexTip, indexProximal, thumbTip, middleTip, ringTip, palm;
        public Vector3 pointDir;
        public bool pointing, pinching;
    }

    public class HandInput : MonoBehaviour
    {
        [Tooltip("The XR rig's tracking space (OVRCameraRig/TrackingSpace). Joint poses are relative to it.")]
        public Transform trackingSpace;
        public HandState left, right;

#if SOLARPUNK_XRHANDS
        XRHandSubsystem subsystem;
        static readonly List<XRHandSubsystem> found = new List<XRHandSubsystem>();

        void Update()
        {
            if (subsystem == null || !subsystem.running)
            {
                found.Clear();
                SubsystemManager.GetSubsystems(found);
                subsystem = null;
                foreach (var s in found) if (s.running) { subsystem = s; break; }
                if (subsystem == null && found.Count > 0) subsystem = found[0];
            }
            if (subsystem == null) { left.tracked = right.tracked = false; return; }
            Read(subsystem.leftHand, ref left);
            Read(subsystem.rightHand, ref right);
        }

        bool Joint(XRHand hand, XRHandJointID id, out Vector3 p)
        {
            var j = hand.GetJoint(id);
            Pose pose;
            if (j.TryGetPose(out pose))
            {
                p = trackingSpace != null ? trackingSpace.TransformPoint(pose.position) : pose.position;
                return true;
            }
            p = Vector3.zero;
            return false;
        }

        void Read(XRHand hand, ref HandState s)
        {
            s.tracked = hand.isTracked &&
                        Joint(hand, XRHandJointID.IndexTip, out s.indexTip) &&
                        Joint(hand, XRHandJointID.IndexProximal, out s.indexProximal) &&
                        Joint(hand, XRHandJointID.ThumbTip, out s.thumbTip) &&
                        Joint(hand, XRHandJointID.MiddleTip, out s.middleTip) &&
                        Joint(hand, XRHandJointID.RingTip, out s.ringTip) &&
                        Joint(hand, XRHandJointID.Palm, out s.palm);
            if (!s.tracked) { s.pointing = s.pinching = false; return; }
            s.pointDir = (s.indexTip - s.indexProximal).normalized;
            float idx = Vector3.Distance(s.palm, s.indexTip);
            float mid = Vector3.Distance(s.palm, s.middleTip);
            float ring = Vector3.Distance(s.palm, s.ringTip);
            s.pointing = idx > 0.085f && mid < 0.075f && ring < 0.075f;
            s.pinching = Vector3.Distance(s.thumbTip, s.indexTip) < 0.02f;
        }
#else
        void Update() { left.tracked = right.tracked = false; }
#endif
    }
}
