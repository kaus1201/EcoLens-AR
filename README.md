# EcoLens AR

Unity iOS waste segregation assistant with a Python inference service. The repository includes the app scene, its assets, the backend, disposal rules and the 72-item offline catalogue. Downloadable model files and generated builds are excluded.

## Backend
Use Python 3.11 and Git. Initial installation and the first scans need internet access for pretrained weights. From the repository root on macOS:

```sh
cd backend
python3.11 -m venv venv
source venv/bin/activate
python -m pip install -r requirements.txt
python setup_waste_model.py
python app.py
```

The setup script fetches and verifies the waste ViT. Ultralytics and CLIP download missing YOLO-World, YOLOv8n and CLIP weights on first use. Allow downloads to finish before scanning. Check http://127.0.0.1:5001/health. Only use this development server on a trusted local network.

## iPhone
Open unity1 in Unity 6000.6.12f1 with iOS Build Support. Let packages import, then open Assets/Scenes/EcoLensAR.unity. Export an iOS build and sign it in Xcode using your development team and a suitable bundle ID. Connect both devices to the same Wi-Fi. In app settings set the URL to http://<computer-LAN-IP>:5001 and test the connection.

After rule changes, run python export_catalog.py from backend before rebuilding the application.
