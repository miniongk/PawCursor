using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// 关节目标、逆运动学（IK）求解以及连续旋转的 3D 轮廓生成。
// 所有尺寸均以模型单位表示；投影后的关节除了 xy 外还携带深度信息。
internal sealed partial class Cat : IDisposable
{
    // 部位/材质语义 ID 常量：供后续调色、融合或描边/细节绘制区分归属
    const int Trunk = 1, Skull = 2, Ear = 3, Leg = 4, Tip = 8, Yarn = 14, Tail = 16;
    // 尾巴分段数（决定弯曲平滑度与采样密度）
    const int Segments = 26;

    // 4 条腿的爪尖点、膝/肘关节、尾巴分段点（共 Segments + 1 个节点）
    readonly V[] paws = new V[4], knees = new V[4], tail = new V[Segments + 1];
    // 4 条腿的安装锚点（肩/胯投影点）、爪心坐标、爪部局部坐标系
    readonly V[] mounts = new V[4], pawCenters = new V[4];
    readonly Axes[] pawAxes = new Axes[4];

    // 相机空间下的关键点与方向向量
    V center, hips, chest, head, spine, forward, across, back, yarnPos;
    // 躯干长度、站立程度、挤压系数、横向展宽、头部缩放、节拍时钟、毛线球半径
    double length, stand, squish, wide, headSize, beat, yarnRadius;
    // 身体坐标系与头部/面部坐标系
    Axes body, face;
    // 当前帧姿态快照与毛色编号
    Posture p;
    int coat;

    // 体型微调参数集合
    public BodySettings Body { get; set; }
    // 安全读取体型系数 i；未设置 Body 时默认 1.0
    double B(int i) { return Body == null ? 1.0 : Body[i]; }
    // 双前爪中点（可用于抓握/交互参考）
    public V Grip { get { return (paws[0] + paws[1]) * .5; } }

    // 将模型局部坐标 q 缩放（含体积守恒挤压与体型系数）并投影到相机空间
    V Place(V q)
    {
        return center + body.Project(q.x * wide * B(4), (q.y - p.pivot) * squish, q.z * wide * B(3));
    }

    // 主运动学求解：计算躯干、头部防穿模、四肢 IK 与尾巴
    void Solve()
    {
        // 限制挤压范围并计算横向补偿，保持“压扁变宽”的体积感
        squish = Ease.Bound(p.scale, .68, 1.32);
        wide = 1 / Math.Sqrt(squish);

        // 构建身体旋转矩阵与基准中心点
        body = Axes.Camera.Turn(p.yaw, p.pitch, p.roll);
        center = Axes.Camera.Transform(p.offset + V.Y * p.pivot);

        // 投影臀部与胸部，并做地面高度保护（防止侧翻或低趴时穿入地面）
        hips = Place(p.hips); chest = Place(p.chest);
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double floorMin = 8 + 5.4 * rolled;
        double lift = Math.Max(0, floorMin + p.offset.y - Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)));
        center += Axes.Camera.up * lift; hips += Axes.Camera.up * lift; chest += Axes.Camera.up * lift;

        // 计算脊柱长度、前向轴、站立权重（0=趴/卧，1=站立）及局部正交基
        V d = p.chest - p.hips;
        length = Math.Max(1, d.Length);
        forward = d.Unit(V.Z);
        stand = Ease.Ramp(forward.y, .08, .84);
        V flat = new V(d.x, 0, Math.Max(d.z, 10 + 5 * stand)).Unit(V.Z);
        across = V.Y.Cross(flat);
        back = forward.Cross(across).Unit(V.Y);

        // 保持上翻的腹部呈柔和圆弧，避免过度拱起导致凹陷成“瘪坑”
        double arch = Ease.Mix(Ease.Bound(1.2 + .13 * (29 - length), -.8, 3.2), -2.6, rolled);
        spine = V.Mix(p.hips, p.chest, .5) + back * arch;

        // 计算头部朝向与尺寸（受 spark 活力值与体型参数 B(0) 影响）
        face = body.Turn(p.look.x, p.look.y, p.look.z);
        headSize = (1.066 + .012 * p.spark) * B(0);

        // 在步态最高点也保留一点颈部空间；下方地面保护会处理收拢/低头姿态
        head = Place(p.HeadCenter);

        // 用头骨三轴半径在相机 up 方向上的投影估算下巴最低点，防止穿地
        double y = head.Dot(Axes.Camera.up) - p.offset.y;
        V radii = Posture.SkullRadii;
        double right = face.side.Dot(Axes.Camera.up) * radii.x, nose = face.nose.Dot(Axes.Camera.up) * radii.z;
        double brow = face.up.Dot(Axes.Camera.up) * radii.y;
        double bottom = Math.Sqrt(right * right + nose * nose + brow * brow) * headSize;
        if (y < bottom)
        {
            V rise = Axes.Camera.up * (bottom - y);
            head += rise;
            // 翻滚收拢时让整套蜷缩姿态随头顶一起抬升，避免颅骨顶进折叠的前爪
            V carry = rise * p.tuck;
            center += carry; hips += carry; chest += carry;
        }

        // 逐条求解四肢 IK 与尾巴曲线
        for (int i = 0; i < 4; i++) SolveLeg(i, flat);
        SolveTail(flat);
    }

    // 单腿两段式 IK 求解（i: 0=左前, 1=右前, 2=左后, 3=右后）
    void SolveLeg(int i, V flat)
    {
        bool front = i < 2;
        double sign = (i % 2 == 0 ? 1 : -1), twist = front ? p.chestTilt : p.hipTilt;
        // 肩/胯横向偏移与下沉量随站立程度动态调整
        double width = sign * (front ? 8.6 : 9.2 + 2 * stand);
        double drop = front ? 5 + stand : 5 - 4 * stand;

        // 关节起点（考虑胸/髋扭转）与目标落点（加踝高补偿）
        V joint = (front ? p.chest : p.hips) + flat * (front ? 1 + 9.5 * stand : 2.5 * stand)
            + across * (width * Math.Cos(twist) + drop * Math.Sin(twist))
            + V.Y * (width * Math.Sin(twist) - drop * Math.Cos(twist));
        V target = p.Foot(i) + V.Y * Posture.AnkleHeight;

        // 计算骨骼向量、伸展倍率与三角弯曲高度
        V ray = target - joint;
        V axis = ray.Unit(V.Y * (-1));
        double reach = ray.Length;
        double bone = (front ? 10.5 * B(6) : 11.5 * B(7));

        // 随手腕方向变化保持肘/膝留在符合解剖学的一侧
        double horizontal = axis.Dot(across);
        V bend = (flat * (front ? -1 : 1) + across * (sign * .29) + V.Y * ((front ? -1 : 1) * .75 * horizontal * horizontal))
            .Reject(axis).Unit(across * sign);
        double extension = Ease.Bound(reach / (bone * 1.97), 1, 1.8);
        double radius = bone * extension;
        double flex = Math.Sqrt(Math.Max(.01, radius * radius - .25 * reach * reach));

        mounts[i] = Place(joint);
        V elbow = (joint + target) * .5 + bend * flex;

        // 抬腕/举爪时，让铰链先向外下方摆动并位于圆润手腕下方
        double wrist = i == 0 ? p.wristL : i == 1 ? p.wristR : 0;
        if (wrist > 0)
        {
            V hinge = V.Mix(joint, target, .54) + across * (sign * 5) - V.Y * 5 + flat * 2;
            elbow = V.Mix(elbow, hinge, wrist);
        }

        // 舔毛/擦脸时将前腿肘部向外侧翻出，避免走步时的内折方向划过头部
        if (front && sign * p.groom > 0)
        {
            double up = Ease.Ramp(target.y, 43, 57);
            V outside = V.Mix(joint, target, .52) + across * (sign * (5 + 4.0 * up))
                + flat * (5.8 + 3.9 * up) - V.Y * 9.7;
            elbow = V.Mix(elbow, outside, sign * p.groom);
        }

        // 蜷缩成团时把四肢收向肋侧，防止前后腿交叉穿模
        if (p.tuck > 0)
        {
            V folded = V.Mix(joint, target, .48) + across * (sign * (front ? 6 : 4.8)) + flat * (front ? -3 : .8);
            elbow = V.Mix(elbow, folded, p.tuck);
        }

        knees[i] = Place(elbow);
        paws[i] = Place(target);
        SolvePaw(i);
    }

    // 尾巴平行输运求解：逐段推进局部标架，兼顾贴地滑行与蜷缩绕身
    void SolveTail(V flat)
    {
        double heading = p.tailSide, rise = p.tailRise;
        // 尾根初始方向与局部正交标架（course/aim 为切向，right 为侧向，up 为法向）
        V course = across * Math.Sin(heading) - flat * Math.Cos(heading);
        V right = across * Math.Cos(heading) + flat * Math.Sin(heading);
        V aim = course * Math.Cos(rise) + V.Y * Math.Sin(rise);
        V up = V.Y * Math.Cos(rise) - course * Math.Sin(rise);

        // 尾根锚点与地面高度保护（蜷缩时减弱贴地权重）
        V root = p.hips - flat * (3 + 7 * stand) - forward * (9 + stand) + back * (3 * (1 - stand));
        V point = Place(root);
        double floor = 4.55 + p.offset.y;
        double altitude = point.Dot(Axes.Camera.up);
        double floorWeight = p.ground * (1 - p.tuck);
        point += Axes.Camera.up * (floorWeight * Math.Max(0, floor - altitude));
        tail[0] = point;

        double step = 52.0 * B(12) / Segments;
        V flatMotion = body.Transform(aim).Reject(Axes.Camera.up).Unit(body.nose * (-1));

        for (int j = 1; j <= Segments; j++)
        {
            double u = (j - .5) / Segments;
            double upRate = p.bend / Segments;
            // 叠加钩尾、行波涟漪与尾尖倾斜
            double turn = (p.hook + 3.5 * p.ripple * Math.Cos(p.wave - u * 3.6) + p.tiltTip * u * u * 3) / Segments;
            V next = (aim + up * upRate + right * turn).Unit(aim);

            V move = body.Transform(V.Mix(aim, next, 1.55).Unit(aim));
            double v = move.Dot(Axes.Camera.up);
            double height = point.Dot(Axes.Camera.up);
            double minY = p.offset.y + 4.55 - 2.75 * Math.Pow(u, .9);

            // 若触及最低高度约束，沿水平面滑行而非缩短或折断尾巴
            if (p.ground > 0 && height + v * step < minY)
            {
                double dy = Ease.Bound((minY - height) / step, -1, 1);
                V plane = move.Reject(Axes.Camera.up).Unit(flatMotion);
                if (plane.Dot(flatMotion) < 0) plane = flatMotion;
                move = V.Mix(move, plane * Math.Sqrt(Math.Max(0, 1 - dy * dy)) + Axes.Camera.up * dy, p.ground);
                next = body.Inverse(move).Unit(aim);
            }
            flatMotion = move.Reject(Axes.Camera.up).Unit(flatMotion);

            point += move * step;
            tail[j] = point;

            // 蜷缩时混合“拖尾”与“盘绕”两条连续路径，避免竖直切线处角度突变
            if (p.tuck > 0)
            {
                double arc = (double)j / Segments;
                double a = -2.01, end = a - 2.09 * arc;
                V folded = tail[0] + body.Transform(flat * (Math.Sin(end) - Math.Sin(a)) +
                    V.Y * (Math.Cos(end) - Math.Cos(a))) * (52 * B(12) / 2.09);
                V trail = tail[0] - body.Transform(flat) * (arc * 49 * B(12));
                double floorGap = minY - trail.Dot(Axes.Camera.up);
                trail += Axes.Camera.up * (floorGap * Ease.Ramp(arc, 0, .84));
                double uFold = Ease.Limit(p.tuck + .14 * arc * Math.Sin(p.tuck * Math.PI));
                V outwards = V.Mix(point, trail, Ease.Ramp(uFold, 0, .57));
                V q = V.Mix(outwards, folded, Ease.Ramp(uFold, .39, 1));
                q += Axes.Camera.up * Math.Max(0, minY - q.Dot(Axes.Camera.up));
                tail[j] = q;
            }

            // 平行输运更新局部正交基，防止扭转累积
            right = right.Reject(next).Unit(right);
            up = right.Cross(next).Unit(up);
            aim = next;
        }
    }

    // 生成躯干与颈部的采样球体（二次贝塞尔插值 + 半径渐变）
    void Spine()
    {
        double width = Ease.Bound(Math.Pow(29 / length, .25), .93, 1.13);
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double ha = (14.75 + 4.2 * stand) * width * B(5), waist = (14.55 + 4.55 * stand + 2.0 * rolled) * width * B(5), shoulder = (14.65 + 1.75 * stand) * width * B(5);
        V ctrl = Place(spine * 2 - (p.hips + p.chest) * .5);

        // 臀 -> 腰 -> 肩 躯干段
        for (int i = 0; i <= 14; i++)
        {
            double t = i / 14.0;
            double r = Ease.Mix(Ease.Mix(ha, waist, t), Ease.Mix(waist, shoulder, t), t);
            Round(V.Quad(hips, ctrl, chest, t), r, Trunk);
        }

        // 肩 -> 头 颈部过渡段
        V neck = V.Mix(chest, head, .42) + body.Transform(forward) * 3;
        for (int i = 1; i < 9; i++)
        {
            double t = i / 9.0;
            Round(V.Quad(chest, neck, head, t), Ease.Mix(shoulder, 11 + 1.6 * stand, Math.Sqrt(t)) * B(5), Trunk);
        }
    }

    // 生成单条腿的采样球体与爪尖椭球
    void DrawLeg(int i)
    {
        bool front = i < 2;
        V anchor = front ? chest : hips;
        // 根部向胸/髋略微回缩，保证肩胯衔接自然
        V a = V.Mix(mounts[i], anchor, .28), b = paws[i];
        V hinge = V.Mix(a, b, .5) + (knees[i] - V.Mix(a, b, .5)) * 1.62;
        double thigh = (front ? 11.5 + .7 * stand : 12.8 + 1.5 * stand) * B(8);
        double elbow = (front ? 7.55 : 8.55 + 1.0 * stand) * B(8);
        int steps = Math.Max(10, (int)((b - a).Length * .55));

        for (int j = 0; j <= steps; j++)
        {
            double t = (double)j / steps;
            double r = Ease.Mix(Ease.Mix(thigh, elbow, t), Ease.Mix(elbow, 5.1, t), t);
            // 前 16% 归入 Trunk 材质，便于与躯干做毛绒融合
            Round(V.Quad(a, hinge, b, t), r, t <= .16 ? Trunk : Leg + i);
        }

        V rTip = Posture.PawRadii;
        Oval(pawCenters[i], pawAxes[i], rTip.x, rTip.y, rTip.z, Tip + i);
    }

    // 计算爪垫中心、局部坐标系与脚底朝向因子
    void SolvePaw(int i)
    {
        bool front = i < 2;
        V b = paws[i], path = (b - knees[i]).Unit(body.nose);
        V ahead = body.Transform(across.Cross(V.Y));
        V dir = V.Mix(ahead, (path + ahead * (front ? .92 : 0)).Unit(ahead), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
        dir = V.Mix(dir, body.up * (-1) - body.nose * .25, p.Curl(i) * .82).Unit(ahead);

        // 相机 Y 轴向下会反转手性；抬腕时平滑过渡到举起朝向
        V x = dir.Cross(body.up).Unit(body.side);
        double wrist = i == 0 ? p.wristL : i == 1 ? p.wristR : 0;
        if (wrist > 0)
        {
            V raised = body.Project(i == 0 ? .32 : -.32, 1, .08).Unit(body.up);
            dir = V.Mix(dir, raised, wrist).Unit(raised);
            x = V.Mix(x, body.side, wrist).Reject(dir).Unit(body.side);
        }
        V y = x.Cross(dir).Unit(body.up);
        V pawCenter = b + dir * (1.8 + 1.7 * wrist) - body.up * .2 + body.nose * (2.1 * wrist);
        Axes pawFrame = new Axes(x, y, dir);
        pawCenters[i] = pawCenter;
        pawAxes[i] = pawFrame;
        legSole[i] = -pawFrame.up.z;
    }

    // 生成单侧耳朵的扇形叠层椭球（sign: -1 左耳, +1 右耳）
    void Ears(int sign)
    {
        double fold = sign == 1 ? p.earL : p.earR;
        double outwards = (sign == 1 ? p.spreadL : p.spreadR) * B(11);
        double size = headSize * .965 * B(9);
        for (int n = 0; n <= 20; n++)
        {
            double u = n / 20.0;
            double height = 19.65 - 27.8 * u, hinge = Math.Max(height, 0);
            double fan = 1 - Math.Pow(1 - u, 1.72);
            double radius = size * (1.16 + 8.6 * Math.Pow(fan, .86)) * B(10);
            double x = 12.25 - fan * 1.1 + hinge * Math.Sin(outwards);
            double y = 12.8 + height + hinge * (Math.Cos(outwards) * Math.Cos(fold) - 1);
            double z = -1.5 - hinge * Math.Sin(fold);
            V origin = head + face.Project(x * sign, y, z) * size;
            Oval(origin, face.Turn(0, -fold, -outwards * sign), radius, 1.4 + fan * 2.2, 1.45 + 8.55 * fan, Ear);
        }
    }

    // 组装整只猫的几何图元（尾巴、躯干、四肢、坐姿补块、头部、双耳、毛线球）
    void Build()
    {
        for (int i = 0; i <= Segments; i++)
            Round(tail[i], (4.55 - 2.72 * Math.Pow((double)i / Segments, .9)) * B(13), Tail + i);
        Spine();
        for (int leg = 0; leg < 4; leg++) DrawLeg(leg);

        // 低臀且未明显侧翻时，在贴地爪间补过渡球体，增强蹲坐/趴窝连贯性
        double sit = Ease.Ramp(p.hips.y, 18, 14) * Ease.Ramp(Math.Abs(p.roll), .6, .15);
        if (sit > 0)
        {
            for (int i = 0; i < 4; i++)
            {
                double press = sit * Ease.Ramp(p.Foot(i).y, 14, 1);
                if (press < .04) continue;
                for (int j = i + 1; j < 4; j++)
                {
                    if (p.Foot(j).y > 4) continue;
                    for (int k = 1; k <= 5; k++)
                        Round(V.Mix(paws[i], paws[j], k / 6.0) - V.Z * 9, 6.9 * press, Trunk);
                }
                if (i < 2 && stand > .05)
                    for (int k = 1; k <= 6; k++)
                        Round(V.Mix(paws[i], chest, k / 7.0) - V.Z * 8, press * stand * (7 + .79 * k), Trunk);
            }
        }

        // 头骨、双耳与伸懒腰时出现的毛线球
        V skull = new V(Posture.SkullRadii.x * headSize * B(1), Posture.SkullRadii.y * headSize * B(2), Posture.SkullRadii.z * headSize * B(2));
        Oval(head, face, skull.x, skull.y, skull.z, Skull);
        Ears(-1); Ears(1);

        yarnRadius = 0;
        if (p.stretch > .06)
        {
            yarnRadius = 10.2 * Ease.Ramp(p.stretch, .06, .42);
            yarnPos = Place(new V(0, yarnRadius + .2, 43.2));
            double floorLift = yarnRadius - yarnPos.Dot(Axes.Camera.up) + p.offset.y;
            if (floorLift > 0) yarnPos += Axes.Camera.up * floorLift;
            Ball(yarnPos, (float)yarnRadius, Yarn);
        }
    }

    // 单帧绘制入口：清空缓冲 -> 求解 -> 配色 -> 建几何 -> 阴影 -> 主体 -> 细节装饰
    public void Draw(Graphics g, int id, Posture pose, double clock)
    {
        p = pose;
        coat = id; beat = clock;
        Clear();
        Solve();
        Palette();
        Build();
        Shadow(g);
        Paint(g);
        Accents(g);
    }
}
