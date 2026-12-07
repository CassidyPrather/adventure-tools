// Block obnoxious effects: for every viewer whose eyes are within a radius
// of the wearer, the screen is covered by a darkened, greyed copy of the
// world as it stood before anything see-through was drawn. Particles,
// see-through effects and the screen-space shaders other avatars put up
// are all drawn after that copy is taken, so the cover hides them, along
// with every other see-through surface (glass, water, a transparent fringe).
//
// It takes two materials of this shader, each on a renderer of its own:
//
//  - one at render queue 2510, just after the opaque world, the sky and
//    the kit's own zones, and before anything else see-through (_Cover 0):
//    it only takes the copy, by the named GrabPass below, and draws nothing;
//  - one at queue 5000, the last there is (_Cover 1), on a renderer whose
//    sorting order is all but the highest there is: its GrabPass finds the
//    copy already taken this frame and reuses it, and its pass covers the
//    screen with it.
//
// A renderer's sorting order outranks its materials' render queues and
// its distance among see-through things, so the cover is drawn after
// everything of every other avatar whatever queue that is in and however
// near it stands. That is why the two are two renderers: the copy has to
// be taken early and the cover drawn late.
//
// If the first one is not drawn, the second takes the copy itself, late,
// and the cover only darkens and greys what is there, effects included.
//
// The mesh is a quad whose four corners all sit on one point, carried by a
// bone at the wearer: which corner each is comes from its UV. The cover is
// drawn half a metre in front of the viewer's eyes, larger than the view,
// so neither the world's far clip nor the shape of a headset's view can
// leave an edge uncovered (in a mirror, 40 m out, beyond the glass).
//
// The cover is drawn over every pixel, whatever the stencil buffer holds.
// Through 0.3.5 it left alone the pixels marked with two stencil bits, which
// the pause's dark and the kit's cards set so as to stay as they were; but
// anybody's material can set a stencil bit, and an avatar whose materials
// happened to set one of those (a lilToon stencil set-up is enough) was left
// in full colour and light with this on. Now what has to stay readable is
// drawn after the cover instead: the pause's dark, its sign and the cards
// are on renderers with the one sorting order above the cover's.
//
// Each renderer's bounds are set to reach the whole radius, but VRChat works
// the bounds of the wearer's own avatar out afresh from where its vertices
// are, and every corner of the cover sits on one point, at the wearer's
// chest, which is out of their own view: their client would never draw it.
// So each mesh also has a triangle whose corners stand the radius away, which
// gives bounds round every eye that is covered. All three of its corners
// have one UV, and this shader places a vertex by its UV, so it is drawn as
// a point.
//
// _Fade, animated from the wearer's synced switch, brings the cover in and
// takes it out over a second or two: the cover is laid over what is there
// with that much opacity, so the change in light is never sudden.
Shader "Wirenook/Effect Blocker"
{
    Properties
    {
        _Fade ("How far it has come on", Range(0, 1)) = 0
        _Radius ("Covers eyes within (m)", Float) = 25
        _Cover ("Draws the cover (1) or only takes the copy (0)", Float) = 1
        _Light ("Light left", Range(0, 1)) = 0.45
        _Grey ("Colour taken", Range(0, 1)) = 0.85
        _Flatten ("Contrast taken", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay+1000"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
            // If a viewer blocks this avatar's shaders, show nothing rather
            // than a black quad in front of their eyes.
            "VRCFallback" = "Hidden"
        }

        GrabPass { "_WirenookBlockedScene" }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            // No stencil test: nothing another avatar leaves in the stencil buffer keeps the cover off it.

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_WirenookBlockedScene);
            float _Fade;
            float _Radius;
            float _Cover;
            float _Light;
            float _Grey;
            float _Flatten;

            // Set by VRChat: non-zero when rendering a mirror.
            float _VRChatMirrorMode;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 grab : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                #if defined(USING_STEREO_MATRICES)
                float3 centreEye = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
                #else
                float3 centreEye = _WorldSpaceCameraPos;
                #endif

                // This eye's own view, so each eye of a headset is covered.
                float3 eye = _WorldSpaceCameraPos;
                float3 right = normalize(UNITY_MATRIX_I_V._m00_m10_m20);
                float3 up = normalize(UNITY_MATRIX_I_V._m01_m11_m21);
                float3 forward = -normalize(UNITY_MATRIX_I_V._m02_m12_m22);

                // A mirror's camera stands behind the mirror and clips at its
                // surface, so in a mirror the cover goes far enough out to be
                // beyond it.
                float distance_ = _VRChatMirrorMode > 0.5 ? 40.0 : 0.5;
                float halfWide = distance_ / abs(UNITY_MATRIX_P._m00);
                float halfHigh = distance_ / abs(UNITY_MATRIX_P._m11);
                float2 corner = (v.uv - 0.5) * 2.0;
                // Three times the view, for an off-centre headset view and a tilted head.
                float3 world = eye + forward * distance_
                    + right * (corner.x * halfWide * 3.0)
                    + up * (corner.y * halfHigh * 3.0);
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));
                o.grab = ComputeGrabScreenPos(o.pos);

                float3 centre = mul(unity_ObjectToWorld, v.vertex).xyz;
                bool outside = distance(centre, centreEye) > _Radius;
                if (outside || _Cover < 0.5 || _Fade <= 0.001)
                {
                    // Collapsing every vertex to one point draws nothing.
                    o.pos = float4(0, 0, 0, 1);
                }

                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 scene = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_WirenookBlockedScene, i.grab.xy / i.grab.w).rgb;
                float grey = dot(scene, float3(0.2126, 0.7152, 0.0722));
                float3 colour = lerp(scene, grey.xxx, _Grey);
                // Closer to a middle grey, so that what flashes in the world
                // itself swings less, and then dimmer.
                colour = lerp(colour, 0.18.xxx, _Flatten);
                colour *= _Light;
                return fixed4(colour, saturate(_Fade));
            }
            ENDCG
        }
    }
}
