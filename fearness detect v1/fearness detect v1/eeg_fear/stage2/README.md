# SEED-IV 第二阶段 P1

本目录保存第二阶段源码。默认输入是用户指定的 SEED-IV 数据路径。命令支持 --data-root、--output、--unit、--seed、--model 和 --protocol。使用 CPU。

在 PowerShell 中进入 D:\PaperCoffin\fearness detect v1\eeg_fear，然后运行以下命令。

    & .\stage2\.venv\Scripts\python.exe -m stage2 audit --protocol P1 --seed 42
    & .\stage2\.venv\Scripts\python.exe -m stage2 smoke --protocol P1 --seed 42 --model C11
    & .\stage2\.venv\Scripts\python.exe -m stage2 features --protocol P1 --seed 42
    & .\stage2\.venv\Scripts\python.exe -m stage2 loso --protocol P1 --seed 42 --model all --workers 6
    & .\stage2\.venv\Scripts\python.exe -m stage2 report --protocol P1 --seed 42 --model all

独立环境安装 Python 3.14.7、PyTorch 2.15.0+cpu 及上层 requirements.txt 的依赖。outputs_stage2/<run-id>/ 保存审计、划分、特征缓存、模型、预测和报告。恢复后的源码具有新代码哈希。再次训练时用 --output 指定新目录，例如 outputs_stage2/P1-seed42-restored，以保留现有实验结果。

本版将来源难以核实的《舌尖上的中国》片段整体合并，按刺激组与被试隔离。整段试次的分类结果尚未用于验证短窗或头环实时识别。
