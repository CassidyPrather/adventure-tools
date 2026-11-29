// Puts the rest of the world out for the people inside a ball: everything
// they see beyond its edge goes dark, and what is inside with them stays as
// it was. A pause does this to the people it has paused.
//
// The mesh is the ball itself, seen from within: only its inner face is
// drawn, and only where it is not hidden. To an eye inside, whatever is
// nearer than the ball's far wall is inside too and hides the wall, so the
// wall is drawn on exactly the pixels that show something outside. It is
// drawn by multiplying what is there already, which is all darkening is; no
// copy of the screen is taken and no depth texture is needed.
//
// Only eyes inside the ball are shown it. The mesh is skinned to a bone that
// may be anywhere and any size, so the shader cannot ask where the ball's
// middle is; each vertex carries the way out from the middle as its normal
// (ShapeMesh.Shell), and the middle is that far back from it: _Radius, which
// the animator sets with the bone's size.
//
// _Spare names a stencil value that marks pixels to leave alone: wirenook
// avatars mark themselves with 128, so the tragedian is never put out with
// the room.
//
// Every pixel it darkens it also marks, with the stencil bit _Mark (8), so
// that Wirenook/Effect Blocker, drawn later over the whole view from a copy
// of the screen taken before this, knows to leave those pixels as they are:
// with both on, what lies beyond a pause stays put out. _Ref is _Spare and
// _Mark together, because a pass has one reference for its test and its
// write.
Shader "Wirenook/Stage Dark"
{
    Properties
    {
        _Dark ("How far it has come on", Range(0, 1)) = 0
        _Depth ("How much of the light is taken", Range(0, 1)) = 0.93
        _Radius ("Radius of the ball (m)", Float) = 12
        _Spare ("Stencil value that marks pixels to leave alone", Float) = 128
        _Mark ("Stencil bit it leaves on what it darkens", Float) = 8
        _Ref ("_Spare and _Mark together", Float) = 136
    }

    SubShader
    {
        Tags
        {
            // After everything else in the room, see-through things and the
            // sky included; before what is drawn straight onto the screen.
            "Queue" = "Overlay-20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
            // If a viewer blocks this avatar's shaders, show nothing rather
            // than a solid ball round the table.
            "VRCFallback" = "Hidden"
        }

        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend Zero SrcColor
            Stencil
            {
                Ref [_Ref]
                ReadMask [_Spare]
                WriteMask [_Mark]
                Comp NotEqual
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float _Dark;
            float _Depth;
            float _Radius;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);

                #if defined(USING_STEREO_MATRICES)
                float3 eye = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
                #else
                float3 eye = _WorldSpaceCameraPos;
                #endif

                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 outward = normalize(UnityObjectToWorldNormal(v.normal));
                float3 middle = world - outward * _Radius;
                // A little inside the edge, so that the dark does not flicker
                // on and off for someone standing on the line.
                bool outside = distance(middle, eye) > _Radius * 0.985;
                if (outside || _Dark <= 0.001)
                {
                    // Collapsing every vertex to one point draws nothing.
                    o.pos = float4(0, 0, 0, 1);
                }

                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float left = 1.0 - _Depth * _Dark;
                return fixed4(left, left, left, 1);
            }
            ENDCG
        }
    }
}
