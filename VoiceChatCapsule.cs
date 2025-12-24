using UnityEngine;
using UnityEngine.UI; // 
using UnityEngine.Networking;
using System.Collections;
using System.Text;
using System;
using Newtonsoft.Json.Linq;
using System.IO;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using TMPro; // 

public class VoiceChatCapsule : MonoBehaviour
{
    [Header("API密钥配置")]
    public string zhipuApiKey = "";

    [Header("模型配置")]
    public string glm4VoiceModel = "glm-4-voice";

    [Header("音色配置")]
    public string voiceType = "crystal";

    [Header("UI组件")]
    public Button talkButton;
    public TextMeshProUGUI userSpeechText;    
    public Text aiResponseText;               
    public AudioSource audioSource;

    [Header("VR交互设置")]
    public XRNode leftHandNode = XRNode.LeftHand;
    public XRNode rightHandNode = XRNode.RightHand;
    public InputHelpers.Button vrInteractButton = InputHelpers.Button.Trigger;
    public float activationThreshold = 0.1f;

    [Header("测试模式")]
    public bool testMode = false;

    private AudioClip recordingClip;
    private bool isProcessing = false;

    void Start()
    {
        zhipuApiKey = zhipuApiKey?.Trim();

        InitializeVR();

        if (ValidateComponents() == false) return;

        talkButton.onClick.AddListener(OnButtonClick);
        aiResponseText.text = "点击圆形按钮开始对话\n或按VR手柄扳机键";
        userSpeechText.text = "";

        ValidateVoiceType();
        Debug.Log("GLM-4-Voice VR版(Unity Text)初始化完成");
    }

    void InitializeVR()
    {
        XRSettings.enabled = true;
        Debug.Log("VR模式已启用");
    }

    void Update()
    {
        CheckVRInput(leftHandNode);
        CheckVRInput(rightHandNode);

#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.Space) && !isProcessing)
        {
            Debug.Log("[编辑器模拟] 空格键触发对话");
            OnButtonClick();
        }
#endif
    }

    void CheckVRInput(XRNode handNode)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(handNode);
        if (device.isValid)
        {
            bool triggerValue;
            if (device.TryGetFeatureValue(CommonUsages.triggerButton, out triggerValue) && triggerValue)
            {
                if (!isProcessing)
                {
                    Debug.Log($"[{handNode}] 扳机键触发对话");
                    OnButtonClick();
                }
            }
        }
    }

    void ValidateVoiceType()
    {
        string[] validVoices = { "crystal", "bingo", "cheery", "amber" };
        if (!Array.Exists(validVoices, v => v == voiceType))
        {
            Debug.LogError($"音色 '{voiceType}' 无效，已重置为 crystal");
            voiceType = "crystal";
        }
    }

    bool ValidateComponents()
    {
        if (talkButton == null || userSpeechText == null || aiResponseText == null || audioSource == null)
        {
            Debug.LogError("错误：UI组件或AudioSource未连接！");
            aiResponseText.text = "错误：请检查组件连接！";
            return false;
        }
        return true;
    }

    public void OnButtonClick()
    {
        if (!isProcessing) StartCoroutine(DoVoiceChat());
        else Debug.LogWarning("操作正在进行中...");
    }

    IEnumerator DoVoiceChat()
    {
        isProcessing = true;
        talkButton.interactable = false;
        aiResponseText.text = "正在听...";
        userSpeechText.text = "";

        string errorMessage = "";
        string aiResponseContent = "";
        string aiAudioBase64 = "";

        // ========== 录音 ==========
        if (!testMode)
        {
            string micDevice = Microphone.devices.Length > 0 ? Microphone.devices[0] : null;
            if (micDevice == null)
            {
                errorMessage = "未检测到麦克风";
                userSpeechText.text = "[错误] 无麦克风";
            }
            else
            {
                userSpeechText.text = "[录音] 正在录音（10秒）...";
                recordingClip = Microphone.Start(micDevice, false, 10, 16000);

                if (recordingClip == null)
                {
                    errorMessage = "录音启动失败";
                    userSpeechText.text = "[错误] 录音失败";
                }
                else
                {
                    yield return new WaitForSeconds(10);
                    Microphone.End(micDevice);
                    userSpeechText.text = "[完成] 录音完成，正在发送...";
                }
            }
        }
        else
        {
            userSpeechText.text = "[测试] 测试模式，跳过录音";
            yield return new WaitForSeconds(1);
        }

        // ========== API调用 ==========
        if (string.IsNullOrEmpty(errorMessage))
        {
            aiResponseText.text = "AI思考中...";
            yield return new WaitForSeconds(0.5f);

            string resultText = "";
            string resultAudio = "";

            yield return StartCoroutine(CallGLM4VoiceAPI(recordingClip,
                (text, audio) => { resultText = text; resultAudio = audio; }));

            aiResponseContent = resultText;
            aiAudioBase64 = resultAudio;

            if (aiResponseContent.StartsWith("Error:"))
                errorMessage = aiResponseContent;
        }

        // ========== 播放音频 ==========
        float waitTime = 0f;
        if (string.IsNullOrEmpty(errorMessage) && !string.IsNullOrEmpty(aiAudioBase64))
        {
            userSpeechText.text = "[播放] AI正在说话...";

            byte[] audioBytes = null;
            string tempPath = "";
            UnityWebRequest audioRequest = null;
            AudioClip clip = null;

            try
            {
                audioBytes = Convert.FromBase64String(aiAudioBase64);
                tempPath = Path.Combine(Application.persistentDataPath, "ai_response.wav");
                File.WriteAllBytes(tempPath, audioBytes);

                audioRequest = UnityWebRequestMultimedia.GetAudioClip("file://" + tempPath, AudioType.WAV);
            }
            catch (Exception e)
            {
                Debug.LogError($"音频准备失败：{e.Message}");
            }

            if (audioRequest != null)
            {
                yield return audioRequest.SendWebRequest();

                try
                {
                    if (audioRequest.result == UnityWebRequest.Result.Success)
                    {
                        clip = DownloadHandlerAudioClip.GetContent(audioRequest);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"音频加载失败：{e.Message}");
                }

                audioRequest?.Dispose();

                try { File.Delete(tempPath); } catch { }
            }

            if (clip != null)
            {
                audioSource.clip = clip;
                audioSource.Play();
                waitTime = clip.length + 0.5f;
            }
        }

        if (waitTime > 0f)
        {
            yield return new WaitForSeconds(waitTime);
        }

        CleanUpRecording();
        isProcessing = false;
        talkButton.interactable = true;

        if (!string.IsNullOrEmpty(errorMessage))
        {
            aiResponseText.text = "[错误] " + errorMessage.Replace("Error:", "");
            userSpeechText.text = "";
        }
        else
        {
            aiResponseText.text = "AI：" + aiResponseContent;
            userSpeechText.text = "[完成] 对话完成";
        }
    }

    IEnumerator CallGLM4VoiceAPI(AudioClip audioClip, System.Action<string, string> callback)
    {
        string resultText = "Error:处理失败";
        string audioBase64Result = "";

        byte[] wavBytes = testMode ? GenerateTestWAV() : ConvertAudioClipToWAVWithHeader(audioClip);
        if (wavBytes == null || wavBytes.Length == 0)
        {
            callback(resultText, audioBase64Result);
            yield break;
        }

        string base64Audio = Convert.ToBase64String(wavBytes);

        var requestBody = new
        {
            model = glm4VoiceModel,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "input_audio",
                            input_audio = new { data = base64Audio, format = "wav" }
                        }
                    }
                }
            },
            voice = new { type = voiceType },
            audio = new { format = "wav", sample_rate = 16000 },
            do_sample = true,
            temperature = 0.8f,
            top_p = 0.6f,
            max_tokens = 1024
        };

        string json = JObject.FromObject(requestBody).ToString();
        byte[] bodyRaw = Encoding.UTF8.GetBytes(json);

        UnityWebRequest request = null;
        try
        {
            request = new UnityWebRequest("https://open.bigmodel.cn/api/paas/v4/chat/completions", "POST");
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Authorization", $"Bearer {zhipuApiKey.Trim()}");
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = 30;
        }
        catch (Exception e)
        {
            Debug.LogError($"创建请求失败：{e.Message}");
            callback(resultText, audioBase64Result);
            yield break;
        }

        yield return request.SendWebRequest();

        try
        {
            if (request.result == UnityWebRequest.Result.Success)
            {
                string jsonResponse = request.downloadHandler.text;
                JObject obj = JObject.Parse(jsonResponse);

                resultText = obj["choices"]?[0]?["message"]?["content"]?.ToString()?.Trim() ?? "无内容";
                audioBase64Result = obj["choices"]?[0]?["message"]?["audio"]?["data"]?.ToString() ?? "";
            }
            else
            {
                Debug.LogError($"API错误：{request.error} 状态码：{request.responseCode}");
                resultText = request.responseCode == 403 ?
                    "Error:权限不足，请在智谱控制台开通GLM-4-Voice" :
                    $"Error:{request.responseCode}";
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"解析失败：{e.Message}");
            resultText = "Error:解析失败";
        }
        finally
        {
            request?.Dispose();
        }

        callback(resultText, audioBase64Result);
    }

    byte[] ConvertAudioClipToWAVWithHeader(AudioClip clip)
    {
        if (clip == null) return null;

        try
        {
            float[] samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);

            short bitDepth = 16;
            int sampleRate = clip.frequency;
            short channels = (short)clip.channels;
            int pcmDataLength = samples.Length * 2;

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + pcmDataLength);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write(channels);
                writer.Write(sampleRate);
                writer.Write(sampleRate * channels * bitDepth / 8);
                writer.Write((short)(channels * bitDepth / 8));
                writer.Write(bitDepth);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(pcmDataLength);

                foreach (float sample in samples)
                {
                    short intSample = (short)(Mathf.Clamp(sample, -1f, 1f) * 32767f);
                    writer.Write(intSample);
                }

                return stream.ToArray();
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"音频转换失败：{e.Message}");
            return null;
        }
    }

    byte[] GenerateTestWAV()
    {
        byte[] dummy = new byte[44 + 16000];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(dummy, 0);
        BitConverter.GetBytes(dummy.Length - 8).CopyTo(dummy, 4);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(dummy, 8);
        BitConverter.GetBytes(16).CopyTo(dummy, 16);
        BitConverter.GetBytes((short)1).CopyTo(dummy, 20);
        BitConverter.GetBytes((short)1).CopyTo(dummy, 22);
        BitConverter.GetBytes(16000).CopyTo(dummy, 24);
        BitConverter.GetBytes(32000).CopyTo(dummy, 28);
        BitConverter.GetBytes((short)2).CopyTo(dummy, 32);
        BitConverter.GetBytes((short)16).CopyTo(dummy, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(dummy, 36);
        BitConverter.GetBytes(16000).CopyTo(dummy, 40);
        return dummy;
    }

    void CleanUpRecording()
    {
        if (recordingClip != null)
        {
            Destroy(recordingClip);
            recordingClip = null;
        }
    }
}