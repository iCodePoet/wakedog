package io.github.icodepoet.wakedog.data

import android.content.Context
import android.net.Uri
import android.provider.OpenableColumns
import android.util.Log
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import io.github.icodepoet.wakedog.spec.Catalog
import io.github.icodepoet.wakedog.spec.CommonModels
import io.github.icodepoet.wakedog.spec.ModelFile
import io.github.icodepoet.wakedog.spec.ModelManifest
import io.github.icodepoet.wakedog.spec.Spec
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/** The models on this device. Everything lives in the app's private storage. */
class ModelStore(private val context: Context) {
    val catalog: Catalog = Spec.parseCatalog(
        context.assets.open("catalog.json").bufferedReader().use { it.readText() },
    )

    private val commonDir = context.filesDir.resolve("models/common").apply { mkdirs() }
    private val wordsDir = context.filesDir.resolve("models/words").apply { mkdirs() }
    private val mutex = Mutex()

    private val _commonReady = MutableStateFlow(isCommonReady())
    /** Whether the two models that every word needs are here. */
    val commonReady: StateFlow<Boolean> = _commonReady.asStateFlow()

    private val _words = MutableStateFlow(readWords())
    val words: StateFlow<List<ModelManifest>> = _words.asStateFlow()

    val melspectrogramPath get() = commonFile(CommonModels.MELSPECTROGRAM).path
    val embeddingPath get() = commonFile(CommonModels.EMBEDDING).path
    fun wordPath(id: String): String = wordsDir.resolve("$id.onnx").path

    private fun commonFile(role: String) = commonDir.resolve(catalog.common.file(role).name)

    private fun isCommonReady() = catalog.common.files.all { commonDir.resolve(it.file.name).exists() }

    private fun readWords(): List<ModelManifest> =
        wordsDir.listFiles { file -> file.extension == "json" }.orEmpty().mapNotNull { file ->
            try {
                Spec.parseManifest(file.readText()).takeIf { File(wordPath(it.id)).exists() }
            } catch (e: IllegalArgumentException) {
                Log.w(TAG, "Ignoring ${file.name}", e)
                null
            }
        }.sortedBy { it.displayName }

    /** Gets the list of words that people shared, without those that the catalog already has. */
    suspend fun sharedWords(): List<ModelManifest> = withContext(Dispatchers.IO) {
        val connection = URL(SHARED_LIST).openConnection() as HttpURLConnection
        connection.connectTimeout = 15_000
        connection.readTimeout = 30_000
        val text = try {
            if (connection.responseCode != HttpURLConnection.HTTP_OK) throw IOException("HTTP ${connection.responseCode}")
            ByteArrayOutputStream().also { output ->
                connection.inputStream.use { copy(it, output, MAX_LIST_BYTES) {} }
            }.toString(Charsets.UTF_8.name())
        } finally {
            connection.disconnect()
        }
        Spec.parseSharedList(text).filter { shared -> catalog.words.none { it.id == shared.id } }
    }

    /** Downloads [word], and the common models when they are missing. [onProgress] gets 0..1. */
    suspend fun download(word: ModelManifest, onProgress: (Float) -> Unit) = withContext(Dispatchers.IO) {
        mutex.withLock {
            val missing = catalog.common.files.map { it.file }.filterNot { commonDir.resolve(it.name).exists() }
            val jobs = missing.map { it to commonDir.resolve(it.name) } + (word.file to File(wordPath(word.id)))
            val total = jobs.sumOf { it.first.sizeBytes }.coerceAtLeast(1)
            var done = 0L
            for ((file, target) in jobs) {
                fetch(file, target, isWord = file == word.file) { onProgress((done + it).toFloat() / total) }
                done += file.sizeBytes
            }
            saveManifest(word)
            _commonReady.value = isCommonReady()
            _words.value = readWords()
        }
    }

    /** Copies the .onnx file at [uri] into the app after checking that it is a wake word model. */
    suspend fun import(uri: Uri): ModelManifest = withContext(Dispatchers.IO) {
        mutex.withLock {
            val fileName = displayName(uri)
            val temp = File.createTempFile("import", ".onnx", context.cacheDir)
            try {
                val input = context.contentResolver.openInputStream(uri)
                    ?: throw IOException("Cannot open $fileName")
                val sha256 = input.use { copy(it, temp.outputStream(), Spec.MAX_MODEL_BYTES) {} }
                WakeWordEngine.validateWordModel(temp.path)

                val taken = _words.value.map { it.id } + catalog.words.map { it.id }
                val manifest = ModelManifest(
                    id = Spec.idFromFileName(fileName, taken.toSet()),
                    displayName = fileName.removeSuffix(".onnx").replace('_', ' '),
                    file = ModelFile(fileName, sha256, temp.length()),
                )
                move(temp, File(wordPath(manifest.id)))
                saveManifest(manifest)
                _words.value = readWords()
                manifest
            } finally {
                temp.delete()
            }
        }
    }

    suspend fun delete(id: String) = withContext(Dispatchers.IO) {
        mutex.withLock {
            manifestFile(id).delete()
            File(wordPath(id)).delete()
            _words.value = readWords()
        }
    }

    private fun manifestFile(id: String) = wordsDir.resolve("$id.json")

    private fun saveManifest(manifest: ModelManifest) =
        manifestFile(manifest.id).writeText(Spec.json.encodeToString(ModelManifest.serializer(), manifest))

    private fun displayName(uri: Uri): String {
        val projection = arrayOf(OpenableColumns.DISPLAY_NAME)
        val name = context.contentResolver.query(uri, projection, null, null, null)?.use { cursor ->
            if (cursor.moveToFirst()) cursor.getString(0) else null
        }
        return name ?: uri.lastPathSegment?.substringAfterLast('/') ?: "model.onnx"
    }

    private suspend fun fetch(file: ModelFile, target: File, isWord: Boolean, onBytes: (Long) -> Unit) {
        val url = file.url?.takeIf { it.startsWith("https://") }
            ?: throw IOException("${file.name} has no download address")
        val temp = File(target.path + ".part")
        val connection = URL(url).openConnection() as HttpURLConnection
        connection.connectTimeout = 15_000
        connection.readTimeout = 30_000
        try {
            if (connection.responseCode != HttpURLConnection.HTTP_OK) {
                throw IOException("${file.name}: HTTP ${connection.responseCode}")
            }
            val sha256 = connection.inputStream.use { copy(it, temp.outputStream(), file.sizeBytes, onBytes) }
            if (sha256 != file.sha256) throw IOException("${file.name}: the downloaded file is damaged")
            // Anyone can share a word, so it gets the same check as an imported file.
            if (isWord) WakeWordEngine.validateWordModel(temp.path)
            move(temp, target)
        } finally {
            connection.disconnect()
            temp.delete()
        }
    }

    /** Copies at most [limit] bytes and returns the SHA-256 of what was copied. */
    private suspend fun copy(input: InputStream, target: OutputStream, limit: Long, onBytes: (Long) -> Unit): String {
        val digest = MessageDigest.getInstance("SHA-256")
        val buffer = ByteArray(64 * 1024)
        var total = 0L
        target.use { output ->
            while (true) {
                currentCoroutineContext().ensureActive()
                val read = input.read(buffer)
                if (read < 0) break
                total += read
                if (total > limit) throw IOException("The file is larger than expected")
                digest.update(buffer, 0, read)
                output.write(buffer, 0, read)
                onBytes(total)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it) }
    }

    private fun move(from: File, to: File) {
        if (!from.renameTo(to)) throw IOException("Cannot save ${to.name}")
    }

    private companion object {
        const val TAG = "ModelStore"
        const val MAX_LIST_BYTES = 5L * 1024 * 1024

        /** The words that people shared. See spec/README.md. */
        const val SHARED_LIST = "https://raw.githubusercontent.com/iCodePoet/wakedog-models/main/index.json"
    }
}
