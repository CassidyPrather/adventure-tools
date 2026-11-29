// A screen notice for the people inside a place: one card from an atlas,
// drawn as a head-locked panel in front of every viewer whose eyes are
// within a radius of a point in the world, and of nobody else. A pause says
// so with it to exactly the people it has paused.
//
// It is Wirenook/Screen Notice with a different test for who sees it. The
// mesh is a quad whose four corners all sit on the point (a bone carries
// them there); which corner each is comes from its UV, and where the card is
// drawn comes from the viewer's own view.
//
// The same card can also be put up for the people outside: a quad whose
// normal points down (ShapeMesh.Corners with a facing of Vector3.down) is a
// sign standing over the point instead, turned to face each viewer whose
// eyes are beyond the radius, and drawn among the world's surfaces rather
// than over them. _Billboard says how far it has come on. Those inside see
// no sign, and those outside no card on their screen.
Shader "Wirenook/Stage Notice"
{
    Properties
    {
        _MainTex ("Card atlas", 2D) = "white" {}
        _Columns ("Atlas columns", Float) = 4
        _Rows ("Atlas rows", Float) = 2
        _Index ("Card index", Float) = 0
        _Show ("Show", Range(0, 1)) = 0
        _Radius ("Shown to eyes within (m)", Float) = 3
        _Size ("Card width (m)", Float) = 0.5
        _Distance ("Distance from the eyes (m)", Float) = 1.6
        _Height ("Height above the centre of view (m)", Float) = 0.42
        _Billboard ("Sign for those outside", Range(0, 1)) = 0
        _BillboardHeight ("Sign height above the point (m)", Float) = 2.1
        _BillboardSize ("Sign width, nearest (m)", Float) = 2.4
        _BillboardGrowth ("Sign width per metre away", Float) = 0.12
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float _Columns;
    float _Rows;
    float _Index;
    float _Show;
    float _Radius;
    float _Size;
    float _Distance;
    float _Height;
    float _Billboard;
    float _BillboardHeight;
    float _BillboardSize;
    float _BillboardGrowth;

    // Set by VRChat: non-zero when rendering a mirror, or a handheld
    // camera or screenshot.
    float _VRChatMirrorMode;
    float _VRChatCameraMode;

    struct appdata
    {
        float4 vertex : POSITION;
        float3 normal : NORMAL;
        float2 uv : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct v2f
    {
        float4 pos : SV_POSITION;
        float2 uv : TEXCOORD0;
        float alpha : TEXCOORD1;
        UNITY_VERTEX_OUTPUT_STEREO
    };

    float3 CentreEye()
    {
        #if defined(USING_STEREO_MATRICES)
        return (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
        #else
        return _WorldSpaceCameraPos;
        #endif
    }

    float2 AtlasUv(float2 corner)
    {
        float column = fmod(_Index, _Columns);
        float row = floor(_Index / _Columns);
        // Card 0 is the top-left of the image; V runs bottom-up.
        return (float2(column, _Rows - 1.0 - row) + corner) / float2(_Columns, _Rows);
    }

    // The card on the screen of a viewer inside.
    v2f Card(appdata v)
    {
        v2f o;
        UNITY_SETUP_INSTANCE_ID(v);
        UNITY_INITIALIZE_OUTPUT(v2f, o);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

        float3 eye = CentreEye();
        float3 right = normalize(unity_CameraToWorld._m00_m10_m20);
        float3 up = normalize(unity_CameraToWorld._m01_m11_m21);
        float3 forward = normalize(unity_CameraToWorld._m02_m12_m22);

        // Capped as a share of what is visible at the card's
        // distance, so a narrow view does not push it off the edge.
        float halfView = _Distance / abs(UNITY_MATRIX_P._m11);
        float width = min(_Size, halfView * 0.9);
        float lift = min(_Height, halfView * 0.62);

        float2 corner = v.uv - 0.5;
        float settle = (1.0 - _Show) * width * 0.1;
        float3 world = eye
            + forward * _Distance
            + up * (lift + settle + corner.y * width * 0.5)
            + right * (corner.x * width);
        o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));

        // Every corner rests on the point itself.
        float3 centre = mul(unity_ObjectToWorld, v.vertex).xyz;
        bool outside = distance(centre, eye) > _Radius;
        bool sign = UnityObjectToWorldNormal(v.normal).y < 0.0;
        // For the people present, not for their photos or every mirror in the room.
        bool secondary = _VRChatMirrorMode > 0.5 || _VRChatCameraMode > 0.5;
        if (sign || outside || secondary || _Show <= 0.001)
        {
            // Collapsing every vertex to one point draws nothing.
            o.pos = float4(0, 0, 0, 1);
        }

        o.uv = AtlasUv(v.uv);
        o.alpha = _Show;
        return o;
    }

    // The sign over the point, for a viewer outside.
    v2f Sign(appdata v)
    {
        v2f o;
        UNITY_SETUP_INSTANCE_ID(v);
        UNITY_INITIALIZE_OUTPUT(v2f, o);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

        float3 eye = CentreEye();
        float3 point_ = mul(unity_ObjectToWorld, v.vertex).xyz;
        float3 centre = point_ + float3(0, _BillboardHeight, 0);
        float3 away = eye - centre;
        float3 flat = float3(away.x, 0, away.z);
        flat = dot(flat, flat) > 1e-6 ? normalize(flat) : float3(0, 0, 1);
        // Upright, and turned to face the viewer: its right is theirs.
        float3 right = cross(float3(0, 1, 0), -flat);
        // Grows with distance, so it can still be read from across a room.
        float width = max(_BillboardSize, length(away) * _BillboardGrowth);
        float2 corner = v.uv - 0.5;
        float3 world = centre + right * (corner.x * width) + float3(0, corner.y * width * 0.5, 0);
        o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));

        bool inside = distance(point_, eye) <= _Radius;
        bool sign = UnityObjectToWorldNormal(v.normal).y < 0.0;
        if (!sign || inside || _Billboard <= 0.001)
        {
            o.pos = float4(0, 0, 0, 1);
        }

        o.uv = AtlasUv(v.uv);
        o.alpha = _Billboard;
        return o;
    }

    fixed4 frag(v2f i) : SV_Target
    {
        fixed4 colour = tex2D(_MainTex, i.uv);
        colour.a *= i.alpha;
        return colour;
    }

    // Where the card or the sign is all but solid, a stencil bit (4) that
    // Wirenook/Effect Blocker leaves alone: "paused" stays readable while
    // the blocker covers the rest of the view.
    fixed4 mark(v2f i) : SV_Target
    {
        clip(tex2D(_MainTex, i.uv).a * i.alpha - 0.5);
        return 0;
    }
    ENDCG

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
            // If a viewer blocks this avatar's shaders, show nothing rather
            // than a stray textured quad.
            "VRCFallback" = "Hidden"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        // The card, over everything.
        Pass
        {
            ZTest Always
            CGPROGRAM
            #pragma vertex Card
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }

        // The sign, behind whatever stands in front of it.
        Pass
        {
            ZTest LEqual
            CGPROGRAM
            #pragma vertex Sign
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }

        // The same two again, marking the stencil where they are solid.
        Pass
        {
            ZTest Always
            ColorMask 0
            Stencil { Ref 4 WriteMask 4 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex Card
            #pragma fragment mark
            #pragma multi_compile_instancing
            ENDCG
        }

        Pass
        {
            ZTest LEqual
            ColorMask 0
            Stencil { Ref 4 WriteMask 4 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex Sign
            #pragma fragment mark
            #pragma multi_compile_instancing
            ENDCG
        }
    }
}
