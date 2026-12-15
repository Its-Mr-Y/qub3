#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Renders actual native forms and exercises server validation, without creating an account.
    public sealed class NativeAccountUiSmoke : MonoBehaviour
    {
        // A deferred CaptureScreenshot followed by the next form switch records the
        // wrong form. Call only after WaitForEndOfFrame and copy pixels synchronously.
        static void CaptureFrame(string path)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Destroy(image);
            }
        }

        IEnumerator Start()
        {
            var app = GetComponent<NativeApp>();
            var forms = app.AccountFormsForSmoke;
            string dir =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
                ?? Path.Combine(Application.persistentDataPath, "acceptance");
            Directory.CreateDirectory(dir);
            var cases = new JArray();
            foreach (
                var form in new[]
                {
                    NativeAccountUI.Form.SignIn,
                    NativeAccountUI.Form.Signup,
                    NativeAccountUI.Form.Recovery,
                }
            )
            {
                forms.Switch(form);
                yield return new WaitForSecondsRealtime(.5f);
                yield return new WaitForEndOfFrame();
                CaptureFrame(Path.Combine(dir, "account-" + form + ".png"));
                cases.Add(form.ToString());
            }
            forms.Switch(NativeAccountUI.Form.Signup);
            forms.User = "x"; // Actual accounts.js must reject before pilot/account creation.
            forms.Password = "fixture-native-password";
            forms.Invite = "native-disposable-only";
            forms.PilotName = "Invalid Fixture";
            app.SubmitAccountForSmoke();
            double start = Time.realtimeSinceStartupAsDouble;
            while (app.AccountBusyForSmoke && Time.realtimeSinceStartupAsDouble - start < 15)
                yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            yield return new WaitForEndOfFrame();
            CaptureFrame(Path.Combine(dir, "account-signup-error.png"));
            bool passed =
                !app.AccountBusyForSmoke
                && app.CurrentGame == null
                && forms.Field == "user"
                && forms.Message.StartsWith("Usernames are 3 to 20", StringComparison.Ordinal)
                && forms.Password.Length == 0
                && forms.Invite.Length == 0;
            File.WriteAllText(
                Path.Combine(dir, "native-account-ui.json"),
                new JObject
                {
                    ["passed"] = passed,
                    ["renderedForms"] = cases,
                    ["serverValidationField"] = forms.Field,
                    ["secretsCleared"] = forms.Password.Length == 0 && forms.Invite.Length == 0,
                    ["physicalTextEntryTested"] = false,
                    ["accountCreated"] = false,
                }.ToString()
            );
            Debug.Log("Native account form smoke " + (passed ? "PASS" : "FAIL"));
            yield return new WaitForSecondsRealtime(.5f);
            Application.Quit(passed ? 0 : 1);
        }
    }
}
#endif
