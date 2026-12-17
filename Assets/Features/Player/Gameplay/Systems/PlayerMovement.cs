using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    private Rigidbody2D rb;
    private float moveSpeed;
    private Vector2 inputDirection;
    private Vector2 aimDirection;
    private bool rotateToMouse = false;
    private PlayerDash dash;
    public void Initialize(Rigidbody2D rb, float moveSpeed)
    {
        this.rb = rb;
        this.moveSpeed = moveSpeed;
        dash = GetComponent<PlayerDash>();
        Debug.Log("[PlayerMovement] Succesfully initialized");
    }

    public void SetInput(Vector2 input)
    {
        inputDirection = input;
    }
    public void SetAimTarget(Vector2 mouseWorldPosition)
    {
        rotateToMouse = true;
        aimDirection = mouseWorldPosition - rb.position;
    }
    private void FixedUpdate()
    {
        if (rb == null || rb.bodyType == RigidbodyType2D.Static) return;
        if (dash != null && dash.IsDashing) return; // let skill dashes drive velocity

        // Move
        rb.linearVelocity = inputDirection * moveSpeed;

        // Rotate Toward mouse
        if (rotateToMouse && aimDirection.sqrMagnitude > 0.0001f)
        {
            float aimAngle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg - 90f;
            rb.rotation = aimAngle;
        }
    }
}
