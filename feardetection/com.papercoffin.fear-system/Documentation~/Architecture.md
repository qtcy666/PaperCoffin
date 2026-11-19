# Architecture

Backend/src/fear_system contains acquisition, filtering, feature extraction, model inference and the v1 service. Unity Runtime has a receiver and two UI components. The receiver's mailbox carries the newest decoded message across into Update. The adapter forwards level and simulation status into the same controller used by manual buttons. Editor/Diagnostics contains opt-in checks. Samples~ is excluded from consumers' Assets until explicitly imported. The game owns the Scene 2 hierarchy and startup sequence.
