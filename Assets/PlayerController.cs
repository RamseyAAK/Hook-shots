 using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    // ---- References to Player object pieces --------------------
    public DistanceJoint2D leftConnection;
    public DistanceJoint2D rightConnection;

    public PhysicsMaterial2D frictionMaterial;
    public PhysicsMaterial2D frictionlessMaterial;

    public Material leftRope;
    public Material rightRope;
    //_____________________________________________________________

    // ---- Internal use ------------------------------------------
    private Vector2 leftAim = default;
    private Vector2 rightAim = default;
    private Vector2 leftGripPos_prev = default;
    private Vector2 rightGripPos_prev = default;
    private float rightGrip = default;
    private float leftGrip = default;
    private static int numTrackedGrips = 32;

    private static readonly int _PointOneTwo = Shader.PropertyToID("_PointOneTwo");
    private static readonly int _Length = Shader.PropertyToID("_Length");

    private static LayerMask minusPlayerMask;
    private ContactFilter2D _filter;

    private readonly List<Collider2D> _leftGripHits = new List<Collider2D>(numTrackedGrips);
    private readonly List<Collider2D> _rightGripHits = new List<Collider2D>(numTrackedGrips);

    Rigidbody2D main_rb;
    Rigidbody2D left_rb;
    Rigidbody2D right_rb;
    //_____________________________________________________________

    // ---- Player Config -----------------------------------------
    public float hookshotReach = 6f;
    public float gripRadius = 2f;
    public float gripReach = 6f;
    public float gripStrength = 1f;

    [Header("Motility Toggles")]
    public bool gravity = true;
    public bool body_friction = true;
    //_____________________________________________________________
    

    void Awake()
    {
        minusPlayerMask = ~LayerMask.GetMask("Player");
        _filter = new ContactFilter2D();
        _filter.SetLayerMask(minusPlayerMask);
        _filter.useTriggers = false;
        main_rb = GetComponent<Rigidbody2D>();
    }

    void Start()
    {
        // ---- Enact Player config -------------------------------
        if (gravity) {
            main_rb.gravityScale = 1;
            left_rb.gravityScale = 1;
            right_rb.gravityScale = 1;
        } else {
            main_rb.gravityScale = 0;
            left_rb.gravityScale = 0;
            right_rb.gravityScale = 0;
        }

        if (body_friction) {
            main_rb.sharedMaterial = frictionMaterial;
        } else {
            main_rb.sharedMaterial = frictionlessMaterial;
        }
        //_________________________________________________________

    }

    void Update()
    {
        Vector4 oneTwo = default;
        if (leftConnection.connectedBody != null) {
            // Get and set numbers for hookshot rope visual
            oneTwo.Set(transform.position.x, transform.position.y, leftConnection.connectedBody.transform.TransformPoint(leftConnection.connectedAnchor).x, leftConnection.connectedBody.transform.TransformPoint(leftConnection.connectedAnchor).y);
            leftRope.SetVector(_PointOneTwo, oneTwo);

            // Draw debug line for hookshot connection
            Debug.DrawLine(transform.position, leftConnection.connectedBody.transform.TransformPoint(leftConnection.connectedAnchor), Color.green);
        }

        if (rightConnection.connectedBody != null) {
            //Get and set numbers for hookshot rope visual
            oneTwo.Set(transform.position.x, transform.position.y, rightConnection.connectedBody.transform.TransformPoint(rightConnection.connectedAnchor).x, rightConnection.connectedBody.transform.TransformPoint(rightConnection.connectedAnchor).y);
            rightRope.SetVector(_PointOneTwo, oneTwo);

            // Draw debug line for hookshot connection
            Debug.DrawLine(transform.position, rightConnection.connectedBody.transform.TransformPoint(rightConnection.connectedAnchor), Color.green);
        }
    }

    private void Grip(Vector2 aimValue, float gripValue, ref Vector2 gripPos_prev, List<Collider2D> gripHits) {
        Vector2 gripPos = (Vector2)transform.position + (gripReach * aimValue);
        Vector2 gripPosDiff = gripPos - gripPos_prev;
        int hitCount = Physics2D.OverlapCapsule((gripPos + gripPos_prev) / 2f, new Vector2(gripPosDiff.magnitude + 2f * gripRadius, 2f * gripRadius), CapsuleDirection2D.Horizontal, Mathf.Atan2(gripPosDiff.y, gripPosDiff.x) * Mathf.Rad2Deg, _filter, gripHits);
        DrawCapsule2D((gripPos + gripPos_prev) / 2f, new Vector2(gripPosDiff.magnitude + 2f * gripRadius, 2f * gripRadius), CapsuleDirection2D.Horizontal, Mathf.Atan2(gripPosDiff.y, gripPosDiff.x) * Mathf.Rad2Deg, Color.green);

        // TODO: force should be preportional to relative motion between grip zone and object, not just grip zone movement
        Vector2 totalDiff = default;
        if (gripValue > 0.01) {
            for (int i = 0; i < hitCount; ++i) {
                if (gripHits[i]) {
                    gripHits[i].attachedRigidbody.AddForce(gripPosDiff * gripStrength);
                    totalDiff += gripPosDiff;
                }
            }
        }
        main_rb.AddForce(totalDiff * (-gripStrength));
        gripPos_prev = (Vector2)transform.position + (gripReach * aimValue);
    }

    void FixedUpdate() {
        Grip(leftAim, leftGrip, ref leftGripPos_prev, _leftGripHits);
        Grip(rightAim, rightGrip, ref rightGripPos_prev, _rightGripHits);
    }

    // Read value into provided variable from input action callback context
    private bool validatedInputValue<T>(InputAction.CallbackContext context, ref T value) where T : struct
    {
        try {
            value = context.ReadValue<T>();
            return true;
        }
        catch {
            Debug.Log($"Type mismatch, Looking for: {typeof(T).Name}, Actual type: {context.valueType}");
            return false;
        }
    }

    // Perform Raycast from origin to dir * dist, returning Raycast hit
    private RaycastHit2D HookTrace(Vector2 origin, Vector2 dir, float dist, bool debug)
    {
        RaycastHit2D hit = Physics2D.Raycast(origin, dir, dist, minusPlayerMask);
        if (debug) {
            if (hit.collider) {
                Debug.DrawLine(origin, hit.point, Color.green, 0.5f);
            } else {
                Debug.DrawLine(origin, (dir * dist) + origin, Color.red, 0.5f);
            }
        }

        return hit;
    }

    // ---- Hookshot Fire Events ----------------------------------
    // Master function for FireEvents
    private void FireEvent(InputAction.CallbackContext context, ref Vector2 aimValue, DistanceJoint2D connectionJoint, Material ropeMat) 
    {
        // If action has started ...
        if (context.started) {
            // If there was a connection ...
            if (connectionJoint.connectedBody != null) {
                // Disable connection and unset connected body
                connectionJoint.enabled = false;
                connectionJoint.connectedBody = null;

                // Update material property
                ropeMat.SetFloat(_Length, 0.0f);
            } 
            // Else if there was not a connection and player is aiming ...
            else if (aimValue.magnitude > 0.1) {
                System.Single value = default;
                // If input was valid ...
                if (validatedInputValue<System.Single>(context, ref value)) {
                    // HookTrace and ...
                    RaycastHit2D hit = HookTrace(transform.position, aimValue, hookshotReach, true);
                    // If a rigidbody was hit ...
                    if (hit.rigidbody) {
                        // set connection joint properties
                        connectionJoint.connectedBody = hit.rigidbody;
                        connectionJoint.connectedAnchor = hit.rigidbody.transform.InverseTransformPoint(hit.point);
                        connectionJoint.distance = Vector2.Distance(hit.point, transform.position);

                        // Update material property
                        ropeMat.SetFloat(_Length, connectionJoint.distance * 1.001f);

                        // Enable joint
                        connectionJoint.enabled = true;
                        // Debug.Log(hit.rigidbody);
                    }
                } else {
                    Debug.Log("Fire Value is null");
                } 
            }
        }
    }

    // RightFire event for player input component
    public void RightFire(InputAction.CallbackContext context)
    {
        FireEvent(context, ref rightAim, rightConnection, rightRope);
    }

    // LeftFire event for player input component
    public void LeftFire(InputAction.CallbackContext context)
    {
        FireEvent(context, ref leftAim, leftConnection, leftRope);
    }
    //_____________________________________________________________

    // ---- Hookshot Aim Events -----------------------------------
    // Master function for Aim Events
    private void AimEvent(InputAction.CallbackContext context, ref Vector2 aimValue) 
    {
        if (validatedInputValue<Vector2>(context, ref aimValue)) {
        } else {
            Debug.Log("Aim Value is null");
        } 
    }
    
    // RightAim event for player input component
    public void RightAim(InputAction.CallbackContext context)
    {
        AimEvent(context, ref rightAim);
    }

    // LeftAim event for player input component
    public void LeftAim(InputAction.CallbackContext context)
    {
        AimEvent(context, ref leftAim);   
    }
    //_____________________________________________________________

    // ---- Grip Events -----------------------------------
    // Master function for Grip Events
    private void GripEvent(InputAction.CallbackContext context, ref float gripValue) 
    {
        if (validatedInputValue<float>(context, ref gripValue)) {
        } else {
            Debug.Log("Grip Value is null");
        } 
    }
    
    // RightGrip event for player input component
    public void RightGrip(InputAction.CallbackContext context)
    {
        GripEvent(context, ref rightGrip);
    }

    // LeftAim event for player input component
    public void LeftGrip(InputAction.CallbackContext context)
    {
        GripEvent(context, ref leftGrip);   
    }
    //_____________________________________________________________

    public static void DrawCapsule2D(Vector2 point, Vector2 size, CapsuleDirection2D direction, float angle, Color color, float duration = 0f, int segments = 16)
    {
        bool isVertical = direction == CapsuleDirection2D.Vertical;
        float radius = (isVertical ? size.x : size.y) * 0.5f;
        float length = isVertical ? size.y : size.x;
        
        // Distance from center to the center of each hemispherical cap
        // Clamped to 0 in case the length is smaller than the diameter (making it a circle)
        float halfStraight = Mathf.Max(0f, (length * 0.5f) - radius);

        Quaternion rot = Quaternion.Euler(0f, 0f, angle);
        Vector2 forward = rot * (isVertical ? Vector2.up : Vector2.right);
        Vector2 side = rot * (isVertical ? Vector2.right : Vector2.up);

        Vector2 capCenterA = point + forward * halfStraight;
        Vector2 capCenterB = point - forward * halfStraight;

        // 1. Draw the two straight parallel sides
        Debug.DrawLine(capCenterA + side * radius, capCenterB + side * radius, color, duration);
        Debug.DrawLine(capCenterA - side * radius, capCenterB - side * radius, color, duration);

        // 2. Draw the two semi-circle end caps
        float step = Mathf.PI / segments;
        for (int i = 0; i < segments; i++)
        {
            float a1 = i * step;
            float a2 = (i + 1) * step;

            Vector2 offset1 = (side * Mathf.Cos(a1) + forward * Mathf.Sin(a1)) * radius;
            Vector2 offset2 = (side * Mathf.Cos(a2) + forward * Mathf.Sin(a2)) * radius;

            // Top/Right cap
            Debug.DrawLine(capCenterA + offset1, capCenterA + offset2, color, duration);
            // Bottom/Left cap (mirrored)
            Debug.DrawLine(capCenterB - offset1, capCenterB - offset2, color, duration);
        }
    }
}