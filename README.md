# EcoLens AR

**An iPhone waste-sorting assistant built with Unity, ARKit and Python.** Scan several objects at once, select an item and see how to prepare it for collection under Bengaluru-oriented disposal rules.

An empty bottle and one containing an unknown liquid can look identical. EcoLens asks the user about the contents before choosing a disposal route. For eligible items, completing the preparation checklist reveals an animated virtual bin in the camera view.

## What you can do

- **Scan once, switch items.** Tap a bounding box in the captured photo or choose a detected item from the list.
- **Correct a prediction.** Search the 72-item catalogue even when the inference server is unavailable.
- **Change the condition.** Compare guidance for an empty, contaminated or damaged container without uploading another photo when the server has supplied the choices.
- **Follow the preparation steps.** Check off each step to reveal the AR marker. Undo a step to remove it. Caution messages appear immediately.

## Architecture

```mermaid
flowchart LR
    A[Unity camera] -->|JPEG over Wi-Fi| B[Flask API]
    B --> C[YOLO-World]
    C --> D[Selective CLIP and ViT checks]
    D --> E[Disposal rules]
    E -->|JSON| F[Item and condition picker]
    G[Offline catalogue] --> F
    F --> H[Guidance and checklist]
    H -->|Eligible detections| I[ARKit bin marker]
```

| Component | Implementation |
| --- | --- |
| [iPhone client](unity1/Assets/EcoLens/Scripts/Core/ScanManager.cs) | C# coordinates capture, asynchronous requests, selection and checklist state. |
| [Detection](backend/ml/detector.py) | YOLO-World proposes regions. A waste Vision Transformer and CLIP check selected predictions. YOLOv8n provides fallback detections. Overlapping results are filtered. |
| [Decision engine](backend/decision/guidance.py) | Python builds condition-specific instructions, warnings and destinations from the [catalogue definitions](backend/data). |
| [AR placement](unity1/Assets/EcoLens/Scripts/AR/ARManager.cs) | Unity converts the selected box centre to screen coordinates and raycasts against planes or feature points. If no surface is available, it places a marker along the camera ray. |

## Evaluation

The project compared two versions of the recognition pipeline on the same **169 online images**. The revised version returned six more correct labels and left five additional images unanswered.

| Outcome | Earlier | Revised |
| --- | ---: | ---: |
| Correct | 107 (63.3%) | 113 (66.9%) |
| Incorrect | 53 | 42 |
| No prediction | 9 | 14 |
| Incorrect with score ≥ 0.90 (subset of incorrect) | 15 | 5 |

These results describe this comparison set only. A model score is not a calibrated probability. The 72 entries measure catalogue coverage, not guaranteed recognition.

## Verification

The development test suite passed 111 backend checks. A separate clean-clone check loaded freshly downloaded models, recognised bottle, cup and book fixtures, and confirmed that all 72 bundled catalogue entries match the backend. These software checks are separate from the recognition comparison.

## Run locally

Tested development environment: Apple Silicon Mac, Python 3.11, Unity 6000.6.12f1 with iOS Build Support, Xcode and iPhone 15. Install Git before installing the Python dependencies.

### 1. Start the inference server

From the repository root on macOS:

```bash
cd backend
python3.11 -m venv venv
source venv/bin/activate
python -m pip install -r requirements.txt
python setup_waste_model.py
python -c 'from ml.model_loader import load_model; load_model("yolov8n.pt")'
python app.py
```

The first setup requires internet access. The one-line Python command downloads the fallback detector before the first scan to avoid a network timeout. Keep the pinned PyTorch version because CLIP uses torch.jit.load. The waste classifier setup verifies its downloaded files. Allow the models to load before scanning.

In a second terminal, check the server:

```bash
curl http://127.0.0.1:5001/health
curl -F 'image=@/path/to/photo.jpg' -F 'location=bengaluru' http://127.0.0.1:5001/api/analyze
```

Replace the example image path with a real photo. The [analysis endpoint](backend/routes/analyze.py) returns labels, scores, normalised bounding boxes and disposal choices. It also accepts an optional condition field.

### 2. Build the iPhone app

1. Open `unity1` in Unity Hub and let Unity restore packages.
2. Open `Assets/Scenes/EcoLensAR.unity`. Select the iOS build profile and export the Xcode project.
3. Open the generated project in Xcode. Select your development team, a suitable bundle identifier and a connected ARKit-compatible iPhone. Build and run.
4. Connect the phone and computer to the same trusted Wi-Fi network. In EcoLens settings enter `http://<computer-LAN-IP>:5001` and test the connection. Allow camera and local network access.

The development server uses HTTP. Keep it on a trusted network. Automatic scans send a still image to that server. Manual catalogue lookup works locally.

### 3. Try a demo

Place a bottle, cup and book apart on a well-lit table. Scan once and switch between returned detections. Select the bottle and compare the unknown-liquid and empty-container paths. Complete the applicable checklist, then undo a step.

## Updating disposal rules

Edit the [data files](backend/data) and [guidance functions](backend/decision/guidance.py). From `backend`, run `python export_catalog.py` to refresh the bundled offline catalogue. Restart Flask and rebuild the app.

## Scope and limitations

The prototype analyses individual frames. It does not track moving waste, identify hidden liquids, verify cleaning or locate physical collection bins. Local acceptance rules can change. Confirm uncertain items with the collector.

## Contributors

Kaustubh Rao Kandula and K.M.S Sesha Sai · Department of Artificial Intelligence and Machine Learning, BNMIT
