from flask import Flask

from routes.analyze import analyze_bp

app = Flask(__name__)
app.register_blueprint(analyze_bp)


@app.route("/health")
def health():
    return {"status": "ok"}


if __name__ == "__main__":
    # Prepare both encoders before accepting the first time-limited iPhone request.
    from ml.model_loader import load_model
    from ml.region_classifier import load_classifier
    from ml.specialist import specialist

    load_model()
    load_classifier()
    specialist()
    app.run(host="0.0.0.0", port=5001, debug=False)
