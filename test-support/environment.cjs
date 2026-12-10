const path = require('node:path');
function isolatedEnvironment(input, directory) {
  const env = { ...input };
  for (const key of Object.keys(env))
    if (
      key.startsWith('QUB3_') ||
      ['LAG_MS', 'URL', 'PORT', 'ADMIN_PORT', 'HOST', 'STUB_OPEN', 'PIRATES', 'RIM_HUNTERS'].includes(key)
    )
      delete env[key];
  return Object.assign(env, {
    HOST: '127.0.0.1',
    QUB3_SMTP_HOST: '',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
    QUB3_DATA: path.join(directory, 'default-data', 'qub3.json'),
    QUB3_LEDGER: path.join(directory, 'default-data', 'ledger.jsonl'),
    QUB3_STORE_VERIFY: '1',
    QUB3_STORE_VERIFY_LOG: path.join(directory, 'store-verify.log'),
    // Rendering is test configuration, not a production server setting.
    QUB3_SOFTWARE_WEBGL: input.QUB3_SOFTWARE_WEBGL === '1' ? '1' : '0',
  });
}
module.exports = { isolatedEnvironment };
