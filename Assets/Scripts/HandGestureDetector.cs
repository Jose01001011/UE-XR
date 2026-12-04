using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.Events;

public class HandGestureDetector : MonoBehaviour
{
    // ==========================================
    // INSPECTOR SETTINGS
    // ==========================================

    [Header("Hand Settings")]

    [Tooltip("Enable to track the right hand. Disable to track the left hand.")]
    public bool useRightHand = true;

    [Tooltip("Assign the Camera Offset object from your XR Origin. Converts tracked hand positions into world space.")]
    public Transform trackingSpace;


    [Header("Thumbs Up / Down Settings")]

    [Tooltip("How curled the four fingers must be. Lower values require a tighter fist. Higher values make detection more forgiving.")]
    [Range(-1f, 1f)]
    public float curlThreshold = 0.65f;

    [Tooltip("How vertically the thumb must point. 1 means perfectly vertical. Lower values allow more thumb tilt.")]
    [Range(0f, 1f)]
    public float directionThreshold = 0.75f;

    [Tooltip("Minimum distance in meters between the thumb proximal joint and thumb tip.")]
    [Min(0f)]
    public float thumbExtension = 0.035f;

    [Tooltip("How long the thumbs up or thumbs down gesture must be held before it is detected, in seconds.")]
    [Min(0f)]
    public float holdDuration = 0.25f;


    [Header("Get Low Settings")]

    [Tooltip("How straight the four fingers must be. 1 means perfectly straight. Lower values allow slightly bent fingers.")]
    [Range(0f, 1f)]
    public float straightThreshold = 0.85f;

    [Tooltip("How directly the palm must face the ground. 1 means directly downward. Lower values allow more palm tilt.")]
    [Range(0f, 1f)]
    public float palmDownThreshold = 0.75f;

    [Tooltip("How much the hand can tilt away from horizontal. 0 requires a perfectly horizontal hand. Higher values allow more tilt.")]
    [Range(0f, 1f)]
    public float horizontalTolerance = 0.4f;

    [Tooltip("Minimum vertical distance in meters for each movement. 0.06 equals 6 centimeters.")]
    [Min(0.01f)]
    public float movementDistance = 0.06f;

    [Tooltip("Maximum time in seconds allowed to complete the alternating vertical movements.")]
    [Min(0.1f)]
    public float movementTimeout = 1.5f;

    [Tooltip("Number of alternating vertical movements required. 2 means one movement in each direction. 4 means two complete cycles.")]
    [Min(2)]
    public int requiredMovements = 2;


    [Header("General Settings")]

    [Tooltip("Minimum time in seconds between any two detected gestures. Prevents gestures from triggering too frequently.")]
    [Min(0f)]
    public float cooldown = 1f;


    [Header("Gesture Events")]

    [Tooltip("Invoked when a thumbs up gesture is detected.")]
    public UnityEvent onThumbsUp;

    [Tooltip("Invoked when a thumbs down gesture is detected.")]
    public UnityEvent onThumbsDown;

    [Tooltip("Invoked when the flat hand performs the required vertical movements.")]
    public UnityEvent onGetLow;


    // ==========================================
    // INTERNAL VARIABLES
    // ==========================================

    private XRHandSubsystem handSubsystem;

    private readonly List<XRHandSubsystem> subsystems =
        new List<XRHandSubsystem>();

    private enum Gesture
    {
        None,
        ThumbsUp,
        ThumbsDown,
        GetLow
    }

    private Gesture candidate = Gesture.None;
    private Gesture lastGesture = Gesture.None;

    private float candidateSince;
    private float lastGestureTime = -100f;

    private bool motionStarted;
    private float referenceHeight;
    private float motionStartTime;
    private int movementCount;
    private int lastDirection;


    // ==========================================
    // UPDATE
    // ==========================================

    void Update()
    {
        if (handSubsystem == null || !handSubsystem.running)
        {
            FindHandSubsystem();

            if (handSubsystem == null)
            {
                ResetMotion();
                ProcessGesture(Gesture.None);
                return;
            }
        }

        XRHand hand = useRightHand
            ? handSubsystem.rightHand
            : handSubsystem.leftHand;

        if (!hand.isTracked)
        {
            ResetMotion();
            ProcessGesture(Gesture.None);
            return;
        }

        ProcessGesture(DetectGesture(hand));
    }


    // ==========================================
    // FIND XR HAND SUBSYSTEM
    // ==========================================

    void FindHandSubsystem()
    {
        subsystems.Clear();
        SubsystemManager.GetSubsystems(subsystems);

        handSubsystem = null;

        foreach (var subsystem in subsystems)
        {
            if (subsystem.running)
            {
                handSubsystem = subsystem;
                break;
            }
        }
    }


    // ==========================================
    // GESTURE DETECTION
    // ==========================================

    Gesture DetectGesture(XRHand hand)
    {
        if (!GetPose(hand, XRHandJointID.Palm, out Pose palm) ||
            !GetPose(hand, XRHandJointID.Wrist, out Pose wrist) ||
            !GetPose(hand, XRHandJointID.ThumbTip, out Pose thumb) ||
            !GetPose(hand, XRHandJointID.ThumbProximal,
                out Pose thumbBase))
        {
            ResetMotion();
            return Gesture.None;
        }

        float index = FingerStraightness(hand,
            XRHandJointID.IndexProximal,
            XRHandJointID.IndexIntermediate,
            XRHandJointID.IndexTip);

        float middle = FingerStraightness(hand,
            XRHandJointID.MiddleProximal,
            XRHandJointID.MiddleIntermediate,
            XRHandJointID.MiddleTip);

        float ring = FingerStraightness(hand,
            XRHandJointID.RingProximal,
            XRHandJointID.RingIntermediate,
            XRHandJointID.RingTip);

        float little = FingerStraightness(hand,
            XRHandJointID.LittleProximal,
            XRHandJointID.LittleIntermediate,
            XRHandJointID.LittleTip);

        // Ignore invalid joint data.

        if (index < -1.5f || middle < -1.5f ||
            ring < -1.5f || little < -1.5f)
        {
            ResetMotion();
            return Gesture.None;
        }

        bool fingersCurled =
            index < curlThreshold &&
            middle < curlThreshold &&
            ring < curlThreshold &&
            little < curlThreshold;

        bool fingersStraight =
            index > straightThreshold &&
            middle > straightThreshold &&
            ring > straightThreshold &&
            little > straightThreshold;


        // ======================================
        // THUMBS UP / THUMBS DOWN
        // ======================================

        Vector3 thumbDirection =
            (thumb.position - thumbBase.position).normalized;

        float currentThumbExtension = Vector3.Distance(
            thumb.position, thumbBase.position);

        float thumbVertical =
            Vector3.Dot(thumbDirection, Vector3.up);

        if (fingersCurled &&
            currentThumbExtension > thumbExtension)
        {
            ResetMotion();

            if (thumbVertical > directionThreshold)
                return Gesture.ThumbsUp;

            if (thumbVertical < -directionThreshold)
                return Gesture.ThumbsDown;
        }


        // ======================================
        // GET LOW
        // ======================================

        Vector3 palmNormal =
            palm.rotation * Vector3.down;

        Vector3 handDirection =
            (palm.position - wrist.position).normalized;

        bool palmFacingDown =
            Vector3.Dot(palmNormal, Vector3.down)
            > palmDownThreshold;

        bool handHorizontal =
            Mathf.Abs(Vector3.Dot(
                handDirection, Vector3.up))
            < horizontalTolerance;

        if (fingersStraight &&
            palmFacingDown &&
            handHorizontal)
        {
            if (DetectVerticalMovement(palm.position.y))
                return Gesture.GetLow;
        }
        else
        {
            ResetMotion();
        }

        return Gesture.None;
    }


    // ==========================================
    // FINGER STRAIGHTNESS
    // ==========================================

    float FingerStraightness(
        XRHand hand,
        XRHandJointID proximal,
        XRHandJointID intermediate,
        XRHandJointID tip)
    {
        if (!GetPose(hand, proximal, out Pose a) ||
            !GetPose(hand, intermediate, out Pose b) ||
            !GetPose(hand, tip, out Pose c))
        {
            return -2f;
        }

        Vector3 first =
            (b.position - a.position).normalized;

        Vector3 second =
            (c.position - b.position).normalized;

        return Vector3.Dot(first, second);
    }


    // ==========================================
    // VERTICAL MOVEMENT DETECTION
    // ==========================================

    bool DetectVerticalMovement(float height)
    {
        if (!motionStarted ||
            Time.time - motionStartTime > movementTimeout)
        {
            ResetMotion();

            motionStarted = true;
            referenceHeight = height;
            motionStartTime = Time.time;

            return false;
        }

        float delta = height - referenceHeight;

        // Track the highest or lowest point reached
        // so that direction changes are measured
        // from the actual movement extremity.

        if (lastDirection == 1 && height > referenceHeight)
        {
            referenceHeight = height;
            return false;
        }

        if (lastDirection == -1 && height < referenceHeight)
        {
            referenceHeight = height;
            return false;
        }

        if (Mathf.Abs(delta) >= movementDistance)
        {
            int direction = delta > 0 ? 1 : -1;

            if (direction != lastDirection)
            {
                movementCount++;
                lastDirection = direction;
                referenceHeight = height;
            }
        }

        if (movementCount >= requiredMovements)
        {
            ResetMotion();
            return true;
        }

        return false;
    }


    void ResetMotion()
    {
        motionStarted = false;
        movementCount = 0;
        lastDirection = 0;
    }


    // ==========================================
    // PROCESS DETECTED GESTURE
    // ==========================================

    void ProcessGesture(Gesture gesture)
    {
        if (gesture != candidate)
        {
            candidate = gesture;
            candidateSince = Time.time;
        }

        if (gesture == Gesture.None)
        {
            lastGesture = Gesture.None;
            return;
        }

        if (gesture != Gesture.GetLow &&
            Time.time - candidateSince < holdDuration)
        {
            return;
        }

        if (gesture == lastGesture)
            return;

        if (Time.time - lastGestureTime < cooldown)
            return;

        lastGesture = gesture;
        lastGestureTime = Time.time;

        switch (gesture)
        {
            case Gesture.ThumbsUp:

                Debug.Log("Gesture: Thumbs Up");
                onThumbsUp?.Invoke();
                break;

            case Gesture.ThumbsDown:

                Debug.Log("Gesture: Thumbs Down");
                onThumbsDown?.Invoke();
                break;

            case Gesture.GetLow:

                Debug.Log("Gesture: Get Low");
                onGetLow?.Invoke();
                break;
        }
    }


    // ==========================================
    // GET TRACKED JOINT POSE
    // ==========================================

    bool GetPose(
        XRHand hand,
        XRHandJointID jointID,
        out Pose pose)
    {
        if (!hand.GetJoint(jointID).TryGetPose(out pose))
            return false;

        if (trackingSpace != null)
        {
            pose.position =
                trackingSpace.TransformPoint(pose.position);

            pose.rotation =
                trackingSpace.rotation * pose.rotation;
        }

        return true;
    }
}
