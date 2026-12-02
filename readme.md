# AI_Game_Learn
目标：使用AI制作小游戏
存放位置：D:\AI_Game_Learn

## 目录说明
- notes：学习笔记
     - markdown：学习笔记、技术记录
     - slides：汇报PPT
     - homework：课程作业
- projects：AI 小游戏项目，每个项目单独一个文件夹，数据集、模型权重都放在对应项目内部，每个项目自带 readme.md 说明目标、思路、依赖和运行步骤


- assets_lib：全局素材库（原画、参考图、音效等，项目使用时复制到项目内）
     ├─ art_ref      # 原画、角色设定、美术参考图
     ├─ ui_ref       # UI界面参考、按钮、面板参考
     ├─ audio        # 音效、BGM
     └─ screenshot   # 游戏截图、别人作品截图、灵感参考

- temp：临时文件、压缩包，定期清理



### 小使用约定（方便不乱）

1. 笔记全部放进 notes，markdown 写技术笔记；slides 放汇报 PPT；homework 放课程作业
2. 新项目统一在 projects 新建，文件名和目录自己定，但要在项目内写 readme.md
3. 素材原件统一放在 assets_lib，项目内只用副本
4. 下载包、临时测试文件丢 temp，记得定期清理
5. 所有 md 文档都可以用 WorkBuddy 打开编辑

## 上传仓库

```bash
git add .                        # 把改动过的文件放进暂存区
git commit -m "这里写这次改了什么"  # 打成一个版本快照，存在本地仓库
git push gitee master            # 推到 Gitee 云端
git push github master           # 推到 GitHub 云端
```

