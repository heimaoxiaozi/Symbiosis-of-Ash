using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>
    /// art.json 是“图片资产 ↔ 配置 id”的唯一来源；这里守住两件事：
    /// 1) 每个映射指向的概念图文件真实存在；2) 配置校验能拦住错误的 key / 缺图的首领。
    /// </summary>
    public class ArtConfigTests
    {
        static string FindConceptRoot()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, "Assets", "_Project", "Art", "Concept");
                if (Directory.Exists(p)) return p;
                d = d.Parent;
            }
            Assert.Ignore("未找到 Assets/_Project/Art/Concept（非仓库环境）");
            return null;
        }

        [Test]
        public void EveryArtEntry_PointsToExistingConceptFile()
        {
            var db = TestConfig.Load();
            var root = FindConceptRoot();
            Assert.That(db.Raw.art.Count, Is.GreaterThan(0), "art.json 未加载");
            var missing = new List<string>();
            foreach (var a in db.Raw.art)
                if (!File.Exists(Path.Combine(root, a.concept))) missing.Add($"{a.key} → {a.concept}");
            Assert.That(missing, Is.Empty, "概念图文件不存在:\n" + string.Join("\n", missing));
        }

        [Test]
        public void EveryCompanionBossAndZone_HasArt()
        {
            var db = TestConfig.Load();
            foreach (var c in db.Raw.companions) Assert.That(db.HasArt(c.id), Is.True, "伙伴缺图: " + c.id);
            foreach (var z in db.Raw.zones) Assert.That(db.HasArt(z.zoneId), Is.True, "生态区缺图: " + z.zoneId);
            foreach (var m in db.Raw.monsters)
                if (m.rank == MonsterRank.Boss) Assert.That(db.HasArt(m.id), Is.True, "首领缺图: " + m.id);
        }

        [Test]
        public void BossDisplayNames_FollowConceptArt()
        {
            var db = TestConfig.Load();
            Assert.That(db.Monster("boss_rust_tyrant").nameZh, Is.EqualTo("锈链屠夫"));
            Assert.That(db.Monster("boss_spore_bishop").nameZh, Is.EqualTo("堕落大主教"));
            Assert.That(db.Monster("boss_subway_warden").nameZh, Is.EqualTo("深渊列车长"));
            Assert.That(db.Monster("boss_foundry_colossus").nameZh, Is.EqualTo("熔渣死神"));
            Assert.That(db.Monster("boss_black_sun_herald").nameZh, Is.EqualTo("蚀日先驱者"));
            Assert.That(db.Monster("boss_mother_hive_empress").rank, Is.EqualTo(MonsterRank.Boss));
        }

        [Test]
        public void SharedBossSheet_SplitsTopAndBottom()
        {
            // Boss_Sector01_03 合图：上半锈链屠夫，下半深渊列车长（UV 原点在左下角）
            var db = TestConfig.Load();
            var butcher = db.Art("boss_rust_tyrant").billboardCrop;
            var conductor = db.Art("boss_subway_warden").billboardCrop;
            Assert.That(butcher[1], Is.GreaterThanOrEqualTo(0.5f));
            Assert.That(conductor[1] + conductor[3], Is.LessThanOrEqualTo(0.5f));
        }

        static GameConfig MinimalConfigWithArt(ArtEntryDef entry)
        {
            var cfg = new GameConfig();
            cfg.monsters.Add(new MonsterDef { id = "boss_x", rank = MonsterRank.Boss, baseHp = 100 });
            cfg.art.Add(entry);
            return cfg;
        }

        [Test]
        public void Validate_RejectsUnknownKey_BadCrop_AndBossWithoutArt()
        {
            var errors = new ConfigDatabase(MinimalConfigWithArt(new ArtEntryDef
            {
                key = "boss_typo", kind = ArtKind.Monster, concept = "x.jpeg",
                billboardCrop = new[] { 0.5f, 0.5f, 0.8f, 0.2f },
            })).Validate();
            string all = string.Join("\n", errors);
            Assert.That(all, Does.Contain("boss_typo: 不是已配置的怪物 id"));
            Assert.That(all, Does.Contain("超出 0~1 的 UV 范围"));
            Assert.That(all, Does.Contain("首领 boss_x 缺少概念图映射"));
        }

        [Test]
        public void Validate_FusionKeyMustMatchCompanion()
        {
            var errors = new ConfigDatabase(MinimalConfigWithArt(new ArtEntryDef
            {
                key = "fusion_nobody", kind = ArtKind.Fusion, concept = "x.jpeg",
            })).Validate();
            Assert.That(string.Join("\n", errors), Does.Contain("fusion_nobody: 融合形态 key 必须是 fusion_<伙伴 id>"));
        }
        static string FindSpritesRoot()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, "Assets", "_Project", "Art", "Sprites");
                if (Directory.Exists(p)) return p;
                d = d.Parent;
            }
            Assert.Ignore("未找到 Assets/_Project/Art/Sprites（非仓库环境）");
            return null;
        }

        [Test]
        public void EverySpriteEntry_PointsToExistingPng_AndHasRig()
        {
            var db = TestConfig.Load();
            var root = FindSpritesRoot();
            int count = 0;
            foreach (var a in db.Raw.art)
            {
                if (string.IsNullOrEmpty(a.sprite)) continue;
                count++;
                Assert.That(File.Exists(Path.Combine(root, a.sprite)), Is.True, $"{a.key} → {a.sprite} 不存在");
                Assert.That(a.sprite, Does.EndWith(".png"), "立绘必须是去底后的 PNG: " + a.key);
                Assert.That(a.rig, Is.Not.Null, "立绘缺少 rig: " + a.key);
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(7));
        }

        [Test]
        public void CoverPoseScale_InRange_AndIronjawEnlarged()
        {
            var db = TestConfig.Load();
            foreach (var a in db.Raw.art)
            {
                if (a.rig == null) continue;
                Assert.That(a.rig.coverScale, Is.InRange(0.8f, 1.5f), $"{a.key}: rig.coverScale 超出合理范围");
            }
            // 铁证新造型（2026-12-11）：正面蹲伏图里人物画得比背面待机图大（头部约 1.25 倍），缩到 0.8 让蹲下前后一样大（用户反馈）
            Assert.That(db.Art("ironjaw").rig.coverScale, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(db.Art("ash").rig.coverScale, Is.EqualTo(1f));
        }

        [Test]
        public void ChestRig_InsideImage_AndAshHasStandbyFrontPose()
        {
            var db = TestConfig.Load();
            foreach (var a in db.Raw.art)
            {
                var c = a.rig?.chest;
                if (c == null) continue;
                Assert.That(c.rect, Has.Length.EqualTo(4), $"{a.key}: rig.chest.rect 需要 4 个数");
                Assert.That(c.pivot, Has.Length.EqualTo(2), $"{a.key}: rig.chest.pivot 需要 2 个数");
                Assert.That(c.rect[0] >= 0f && c.rect[1] >= 0f && c.rect[0] + c.rect[2] <= 1f && c.rect[1] + c.rect[3] <= 1f, Is.True, $"{a.key}: rig.chest.rect 超出图片");
                Assert.That(c.rect[2] > 0f && c.rect[3] > 0f, Is.True, $"{a.key}: rig.chest.rect 宽高需 > 0");
            }
            foreach (var a in db.Raw.art)
                foreach (var part in new[] { a.rig?.cape, a.rig?.capeFront })
                {
                    if (part == null) continue;
                    Assert.That(part.rect, Has.Length.EqualTo(4), $"{a.key}: 披风 rect 需要 4 个数");
                    Assert.That(part.pivot, Has.Length.EqualTo(2), $"{a.key}: 披风 pivot 需要 2 个数");
                    Assert.That(part.rect[0] >= 0f && part.rect[1] >= 0f && part.rect[0] + part.rect[2] <= 1f && part.rect[1] + part.rect[3] <= 1f, Is.True, $"{a.key}: 披风 rect 超出图片");
                }
            Assert.That(db.Art("ash").rig.cape, Is.Not.Null, "烬的披风要飘（用户要求）");
            // 用户要求：没有敌人时烬转正面待命（与蹲伏同一张正面图），正面图里胸部会弹
            var ash = db.Art("ash");
            Assert.That(ash.standbySprite, Is.EqualTo(ash.coverSprite));
            Assert.That(ash.rig.chest, Is.Not.Null);
        }

        [Test]
        public void SpriteRigs_ParsedFromJson()
        {
            var db = TestConfig.Load();
            // 阶段B：小队三人换成越肩背身半蹲战斗立绘（_ots），两足、按原图朝向、不悬浮
            foreach (var key in new[] { "ash", "ironjaw", "weeping_halo" })
            {
                var rig = db.Art(key).rig;
                Assert.That(rig.locomotion, Is.EqualTo(Locomotion.Biped), key);
                // 泣环在右翼，立绘预先镜像成朝左（面向中路敌群，持刃手不出画）；其余两人朝右
                Assert.That(rig.baseFacing, Is.EqualTo(key == "weeping_halo" ? -1 : 1), key);
                Assert.That(rig.hoverHeight, Is.EqualTo(0f), key);
            }
            // 烬：瞄准待机 / 开火 / 爆发过载 / 掩体（面向玩家）四张姿态整图 + 命中火花
            var ash = db.Art("ash");
            Assert.That(ash.sprite, Is.EqualTo("Characters/ash_aim_idle.png"));
            Assert.That(ash.attackSprite, Is.EqualTo("Characters/ash_fire.png"));
            // 大招不换专用立绘：沿用原本的开火 / 挥击 / 投掷姿态，只加特效（用户决定）
            foreach (var k in new[] { "ash", "ironjaw", "weeping_halo" })
                Assert.That(string.IsNullOrEmpty(db.Art(k).burstSprite), Is.True, k);
            Assert.That(ash.coverSprite, Is.EqualTo("Characters/ash_cover_hide.png"));
            Assert.That(ash.hitVfxSprite, Is.EqualTo("VFX/vfx_rifle_hit_spark.png"));
            Assert.That(db.Art("ironjaw").sprite, Is.EqualTo("Characters/comp_ironjaw_ots.png"));
            // 泣环：本体为空手图（不得残留悬浮环刃），环刃作为独立飞行物拆件
            // 泣环 5 件套：持刃待机 / 掩体防御 / 空手出手 三张姿态整图 + 独立环刃 + 命中爆裂
            var halo = db.Art("weeping_halo");
            Assert.That(halo.sprite, Is.EqualTo("Characters/qihuan_idle_ready.png"));
            Assert.That(halo.coverSprite, Is.EqualTo("Characters/qihuan_cover_hide.png"));
            Assert.That(halo.attackSprite, Is.EqualTo("Characters/qihuan_throw_release.png"));
            Assert.That(halo.projectileSprite, Is.EqualTo("Characters/qihuan_chakram_blade.png"));
            Assert.That(halo.hitVfxSprite, Is.EqualTo("VFX/vfx_purple_lightning_burst.png"));
            Assert.That(halo.rig.holdPoint, Is.Not.Null.And.Length.EqualTo(2), "泣环需要 HoldPoint：环刃回旋落回待机图持刃处，避免接刃跳位");
            foreach (var key in new[] { "ash", "ironjaw", "weeping_halo" })
                Assert.That(db.Art(key).rig.muzzle, Is.Not.Null.And.Length.EqualTo(2), key + " 需要 MuzzlePoint");
            Assert.That(db.Art("ash").rig.head.pivot.Length, Is.EqualTo(2));
            Assert.That(db.Art("boss_rust_tyrant").sprite, Is.EqualTo("Characters/boss_rust_tyrant.png"));
            Assert.That(db.Art("mob_rust_ghoul").sprite, Is.EqualTo("Characters/enemy_wild_demon.png"));
            Assert.That(db.Art("mob_rust_ghoul").rig.locomotion, Is.EqualTo(Locomotion.Quadruped));
            Assert.That(db.Art("mob_spire_acolyte").sprite, Is.EqualTo("Characters/enemy_cultist.png"));
            Assert.That(db.Art("mob_rust_brute").sprite, Is.EqualTo("Characters/enemy_rust_brute.png"));
        }

        [Test]
        public void Validate_RejectsBadRig()
        {
            var bad = new SpriteRigDef
            {
                baseFacing = 0,
                worldHeight = 0f,
                head = new RigPartDef { rect = new[] { 0.9f, 0.9f, 0.5f, 0.5f }, pivot = new[] { 0.5f, 0.5f } },
                hand = new RigPartDef { rect = new[] { 0.1f, 0.1f, 0.2f, 0.2f }, pivot = new[] { 1.5f } },
                footL = null,
                footR = new RigPartDef { rect = new[] { 0.1f, 0.0f, 0.2f, 0.2f }, pivot = new[] { 0.2f, 0.2f } },
            };
            var errors = new ConfigDatabase(MinimalConfigWithArt(new ArtEntryDef
            {
                key = "boss_x", kind = ArtKind.Monster, concept = "x.jpeg", sprite = "Characters/x.png", rig = bad,
            })).Validate();
            string all = string.Join("\n", errors);
            Assert.That(all, Does.Contain("rig.baseFacing 只能是 1 或 -1"));
            Assert.That(all, Does.Contain("rig.worldHeight 必须大于 0"));
            Assert.That(all, Does.Contain("rig.head.rect 超出 0~1 的 UV 范围"));
            Assert.That(all, Does.Contain("rig.hand.pivot 必须是 [u, v] 两个数"));
            Assert.That(all, Does.Contain("rig.footL 缺失"));
        }

        [Test]
        public void SplitPartSprites_Exist()
        {
            var db = TestConfig.Load();
            var root = FindSpritesRoot();
            foreach (var a in db.Raw.art)
            {
                if (!string.IsNullOrEmpty(a.weaponSprite))
                    Assert.That(File.Exists(Path.Combine(root, a.weaponSprite)), Is.True, $"{a.key} weaponSprite 不存在：{a.weaponSprite}");
                foreach (var (field, rel) in new[] { ("projectileSprite", a.projectileSprite), ("coverSprite", a.coverSprite),
                                                      ("attackSprite", a.attackSprite), ("burstSprite", a.burstSprite), ("hitVfxSprite", a.hitVfxSprite),
                                                      ("moveSideSprite", a.moveSideSprite), ("moveSideMirrorSprite", a.moveSideMirrorSprite),
                                                      ("telegraphSprite", a.telegraphSprite), ("staggerSprite", a.staggerSprite),
                                                      ("standbySprite", a.standbySprite) })
                    if (!string.IsNullOrEmpty(rel))
                        Assert.That(File.Exists(Path.Combine(root, rel)), Is.True, $"{a.key} {field} 不存在：{rel}");
            }
        }

        [Test]
        public void MutantRoster_HasPairedSprites()
        {
            // 变异种 4 怪：常态 + 攻击整图（尺寸一致由 PoseSprites_MatchBodySize 覆盖），攻击图为自由构图；
            // 立绘 .meta 统一 BottomCenter（alignment 7）站地脚点
            var db = TestConfig.Load();
            var root = FindSpritesRoot();
            var expect = new[]
            {
                ("enemy_crawler", Locomotion.Quadruped),
                ("enemy_bonecarapace", Locomotion.Biped),
                ("enemy_boneflyer", Locomotion.Hover),
                ("boss_devourer", Locomotion.Biped),
            };
            foreach (var (key, loco) in expect)
            {
                var a = db.Art(key);
                Assert.That(a.sprite, Is.EqualTo($"Characters/{key}.png"), key);
                Assert.That(a.attackSprite, Is.EqualTo($"Characters/{key}_attack.png"), key);
                Assert.That(a.attackPoseFreeform, Is.True, key + "：正面攻击整图与本体构图不同");
                Assert.That(a.rig.locomotion, Is.EqualTo(loco), key);
                foreach (var rel in new[] { a.sprite, a.attackSprite })
                    Assert.That(File.ReadAllText(Path.Combine(root, rel) + ".meta"), Does.Contain("alignment: 7"), rel + " 必须 BottomCenter");
            }
            Assert.That(db.Art("enemy_boneflyer").rig.hoverHeight, Is.GreaterThan(0f), "骨翼飞行怪要悬空");
        }

        [Test]
        public void PoseSprites_MatchBodySize()
        {
            // 姿态整图共用本体的蒙皮网格与 rig，必须与本体同尺寸（同一裁切框对齐），否则换图时会错位 / 拉伸
            var db = TestConfig.Load();
            var root = FindSpritesRoot();
            foreach (var a in db.Raw.art)
                foreach (var rel in new[] { a.coverSprite, a.attackSprite, a.burstSprite, a.moveSideSprite, a.moveSideMirrorSprite, a.telegraphSprite, a.staggerSprite })
                {
                    if (string.IsNullOrEmpty(rel)) continue;
                    Assert.That(PngSize(Path.Combine(root, rel)), Is.EqualTo(PngSize(Path.Combine(root, a.sprite))), $"{a.key}: {rel} 与本体 {a.sprite} 尺寸不一致");
                }
        }

        static (int, int) PngSize(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                var b = new byte[24];
                fs.Read(b, 0, 24); // PNG IHDR：宽高在第 16..23 字节（大端）
                return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
            }
        }

        [Test]
        public void WeaponSpriteWithoutBody_IsRejected()
        {
            var cfg = new GameConfig();
            cfg.art.Add(new ArtEntryDef { key = "x", concept = "c.png", weaponSprite = "Characters/w.png" });
            var errors = new ConfigDatabase(cfg).Validate();
            Assert.That(errors, Has.Some.Contains("却没有本体 sprite"));
            var cfg2 = new GameConfig();
            cfg2.art.Add(new ArtEntryDef { key = "y", concept = "c.png", coverSprite = "Characters/c.png" });
            Assert.That(new ConfigDatabase(cfg2).Validate(), Has.Some.Contains("却没有本体 sprite"));
        }

        [Test]
        public void SpriteMetas_AreTexture2D()
        {
            // 回归：极简 .meta 被 Unity 6 升级后曾变成 Cube（textureShape: 2），立绘全部读不到
            foreach (var meta in Directory.GetFiles(FindSpritesRoot(), "*.png.meta", SearchOption.AllDirectories))
                StringAssert.DoesNotContain("textureShape: 2", File.ReadAllText(meta), meta);
        }
            [Test]
        public void ModularPartSheets_AreNeverTheInGameFallback()
        {
            // 回归：mob_rust_brute 曾只有“多部位拼贴设定板”概念图（Enemy_Modular_*_Parts），
            // 没有立绘时运行时回退去裁切它，实机画面出现部件拼贴。用部件拆解板当概念参考的条目必须配正式立绘。
            var db = TestConfig.Load();
            var bad = new List<string>();
            foreach (var a in db.Raw.art)
                if (!string.IsNullOrEmpty(a.concept) && a.concept.Contains("_Parts") && string.IsNullOrEmpty(a.sprite))
                    bad.Add(a.key + " → " + a.concept);
            Assert.That(bad, Is.Empty, "这些条目会在实机里显示设定板拼贴：" + string.Join("；", bad));
        }

        [Test]
        public void Crawler_HasExtendedPoses_BottomCenter()
        {
            // 爬行者扩展姿态：3/4 侧身移动（左 + 预镜像右）、跳扑前摇预警、受击硬直；同尺寸、BottomCenter
            var db = TestConfig.Load();
            var root = FindSpritesRoot();
            var a = db.Art("enemy_crawler");
            Assert.That(a.moveSideSprite, Is.EqualTo("Characters/enemy_crawler_run_side.png"));
            Assert.That(a.moveSideMirrorSprite, Is.EqualTo("Characters/enemy_crawler_run_side_mirror.png"));
            Assert.That(a.telegraphSprite, Is.EqualTo("Characters/enemy_crawler_windup.png"));
            Assert.That(a.staggerSprite, Is.EqualTo("Characters/enemy_crawler_stagger.png"));
            foreach (var rel in new[] { a.moveSideSprite, a.moveSideMirrorSprite, a.telegraphSprite, a.staggerSprite })
                Assert.That(File.ReadAllText(Path.Combine(root, rel) + ".meta"), Does.Contain("alignment: 7"), rel + " 必须 BottomCenter");
        }

        [Test]
        public void Boneflyer_Redesign_HasPoses_AndAcidTint()
        {
            // 骨翼重设计：吐酸前摇（酸囊鼓胀）+ 受击硬直；吐酸弹道用交火配置 fxTint 的黄绿色
            var db = TestConfig.Load();
            var a = db.Art("enemy_boneflyer");
            Assert.That(a.telegraphSprite, Is.EqualTo("Characters/enemy_boneflyer_windup.png"));
            Assert.That(a.staggerSprite, Is.EqualTo("Characters/enemy_boneflyer_stagger.png"));
            var tint = db.Monster("enemy_boneflyer").combat.fxTint;
            Assert.That(tint, Is.Not.Null.And.Length.EqualTo(3));
            Assert.That(tint[1], Is.GreaterThan(tint[0]).And.GreaterThan(tint[2]), "酸液黄绿：绿通道最高");
        }
    }
}
