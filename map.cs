using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using System;
using System.Collections;

public class FetchGPSData : MonoBehaviour
{
    // URL of the Google Apps Script
    private string url = "https://script.google.com/macros/s/AKfycbwhpNVmSEwqIX74yVli0_kKJb3iU-lGFfq2yiofXD5vv9KEtwRnRNcFapbilvtBkpt_Wg/exec?action=getData";

    // UI Text component to display data
    public Text displayText;
    // UI RawImage component to display map tile
    public RawImage mapImage;
    // UI Image component for the pin
    public Image pinImage;
    // UI Button components for zoom
    public Button zoomInButton;
    public Button zoomOutButton;

    // Zoom level (default 12, range 0-19 for OpenStreetMap)
    private int zoomLevel = 12;
    private const int MIN_ZOOM = 0;
    private const int MAX_ZOOM = 19;

    // Store last known coordinates for zoom updates
    private float lastLatitude;
    private float lastLongitude;

    // Class to match JSON structure
    [System.Serializable]
    public class GPSData
    {
        public string Date;
        public string Time;
        public float Latitude;
        public float Longitude;
        public float Altitude;
        public float Speed;
        public float Course;
        public int Satellites;
        public float HDOP;
    }

    void Start()
    {
        // Ensure pinImage is properly configured
        if (pinImage != null)
        {
            pinImage.enabled = false; // Hide pin until map is loaded
        }

        // Setup button listeners
        if (zoomInButton != null)
        {
            zoomInButton.onClick.AddListener(ZoomIn);
        }
        if (zoomOutButton != null)
        {
            zoomOutButton.onClick.AddListener(ZoomOut);
        }

        // Fetch data every 5 seconds
        InvokeRepeating(nameof(FetchData), 0f, 5f);
    }

    void ZoomIn()
    {
        if (zoomLevel < MAX_ZOOM)
        {
            zoomLevel++;
            if (lastLatitude != 0 && lastLongitude != 0)
            {
                StartCoroutine(FetchMapTile(lastLatitude, lastLongitude));
            }
            Debug.Log($"Zoomed in to level: {zoomLevel}");
        }
    }

    void ZoomOut()
    {
        if (zoomLevel > MIN_ZOOM)
        {
            zoomLevel--;
            if (lastLatitude != 0 && lastLongitude != 0)
            {
                StartCoroutine(FetchMapTile(lastLatitude, lastLongitude));
            }
            Debug.Log($"Zoomed out to level: {zoomLevel}");
        }
    }

    void FetchData()
    {
        StartCoroutine(GetGPSData());
    }

    IEnumerator GetGPSData()
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                // Log raw response for debugging
                Debug.Log("Raw response: " + request.downloadHandler.text);

                try
                {
                    // Parse JSON
                    GPSData data = JsonUtility.FromJson<GPSData>(request.downloadHandler.text);

                    // Initialize default values
                    string dateTimeStr = "Not available";
                    string timeStr = "Not available";

                    // Parse Date&Time if not null or empty
                    if (!string.IsNullOrEmpty(data.Date))
                    {
                        DateTime dateTime = DateTime.Parse(data.Date).ToLocalTime();
                        dateTimeStr = dateTime.ToString("dd/MM/yyyy HH:mm:ss");
                    }

                    // Parse Time if not null or empty
                    if (!string.IsNullOrEmpty(data.Time))
                    {
                        DateTime time = DateTime.Parse(data.Time).ToLocalTime();
                        timeStr = time.ToString("HH:mm:ss");
                    }

                    // Format display string
                    string output = $"Date: {dateTimeStr}\n" +
                                    $"Lat: {data.Latitude}\n" +
                                    $"Lon: {data.Longitude}\n" +
                                    $"Alt: {data.Altitude}m\n" +
                                    $"Spd: {data.Speed}m/s\n" +
                                    $"Crs: {data.Course}°\n" +
                                    $"Sat: {data.Satellites}\n" +
                                    $"HDOP: {data.HDOP}\n" +
                                    $"Zoom: {zoomLevel}";

                    if (displayText != null)
                        displayText.text = output;
                    Debug.Log(output);

                    // Store coordinates and fetch map tile
                    lastLatitude = data.Latitude;
                    lastLongitude = data.Longitude;
                    StartCoroutine(FetchMapTile(data.Latitude, data.Longitude));
                }
                catch (Exception ex)
                {
                    string error = $"JSON Parsing Error: {ex.Message}";
                    if (displayText != null)
                        displayText.text = error;
                    Debug.LogError(error);
                }
            }
            else
            {
                string error = "Error: " + request.error;
                if (displayText != null)
                    displayText.text = error;
                Debug.LogError(error);
            }
        }
    }

    // Convert latitude and longitude to OpenStreetMap tile coordinates
    private (int x, int y, float xFraction, float yFraction) LatLonToTile(float lat, float lon, int zoom)
    {
        int n = 1 << zoom; // 2^zoom
        double lonNorm = (lon + 180.0) / 360.0 * n;
        int xtile = (int)lonNorm;
        float xFraction = (float)(lonNorm - xtile);

        double latRad = lat * Mathf.Deg2Rad;
        double yNorm = (1.0 - Math.Log(Math.Tan(latRad) + (1 / Math.Cos(latRad))) / Math.PI) / 2.0 * n;
        int ytile = (int)yNorm;
        float yFraction = (float)(yNorm - ytile);

        return (xtile, ytile, xFraction, yFraction);
    }

    IEnumerator FetchMapTile(float latitude, float longitude)
    {
        var (x, y, xFraction, yFraction) = LatLonToTile(latitude, longitude, zoomLevel);
        string tileUrl = $"https://tile.openstreetmap.org/{zoomLevel}/{x}/{y}.png";

        using (UnityWebRequest tileRequest = UnityWebRequestTexture.GetTexture(tileUrl))
        {
            yield return tileRequest.SendWebRequest();

            if (tileRequest.result == UnityWebRequest.Result.Success)
            {
                Texture2D texture = DownloadHandlerTexture.GetContent(tileRequest);
                if (mapImage != null)
                {
                    mapImage.texture = texture;

                    // Position the pin
                    if (pinImage != null)
                    {
                        pinImage.enabled = true;
                        RectTransform pinRect = pinImage.GetComponent<RectTransform>();
                        RectTransform mapRect = mapImage.GetComponent<RectTransform>();

                        // Calculate pixel position within the tile (assuming 256x256 tile)
                        float tileSize = 256f; // Standard OpenStreetMap tile size
                        float pinX = xFraction * mapRect.rect.width;
                        float pinY = (1f - yFraction) * mapRect.rect.height; // Y is inverted in UI space

                        // Adjust for anchor at center of pin (assuming pin's pivot is at bottom center)
                        pinRect.anchoredPosition = new Vector2(
                            pinX - mapRect.rect.width / 2f,
                            pinY - mapRect.rect.height / 2f
                        );
                    }
                }
                Debug.Log($"Map tile loaded: {tileUrl}");
            }
            else
            {
                Debug.LogError($"Failed to load map tile: {tileRequest.error}");
                if (displayText != null)
                    displayText.text = $"Map Tile Error: {tileRequest.error}";
                if (pinImage != null)
                    pinImage.enabled = false;
            }
        }
    }
}
