package io.github.icodepoet.wakedog.spec

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** Kotlin side of the files described in spec/README.md. Nothing here depends on Android. */
object Spec {
    const val SCHEMA_VERSION = 1
    const val PIPELINE = "openwakeword-v1"

    val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        prettyPrint = true
    }

    fun parseCatalog(text: String): Catalog = json.decodeFromString<Catalog>(text).also {
        requireVersion(it.schemaVersion)
        requirePipeline(it.common.pipeline)
        it.words.forEach(::check)
    }

    fun parseManifest(text: String): ModelManifest =
        json.decodeFromString<ModelManifest>(text).also(::check)

    fun parseSettings(text: String): WakeSettings = json.decodeFromString<WakeSettings>(text).also {
        requireVersion(it.schemaVersion)
    }

    private fun check(manifest: ModelManifest) {
        requireVersion(manifest.schemaVersion)
        requirePipeline(manifest.pipeline)
        require(isValidId(manifest.id)) { "Invalid model id: ${manifest.id}" }
    }

    private fun requireVersion(version: Int) =
        require(version == SCHEMA_VERSION) { "Unsupported schemaVersion: $version" }

    private fun requirePipeline(pipeline: String) =
        require(pipeline == PIPELINE) { "Unsupported pipeline: $pipeline" }

    private val idPattern = Regex("[a-z0-9_]{1,64}")

    /** Ids become file names, so they are limited to characters that are safe on every platform. */
    fun isValidId(id: String): Boolean = idPattern.matches(id)

    /** Turns a file name such as "Hey-Claude v2.onnx" into an id that is not in [taken]. */
    fun idFromFileName(fileName: String, taken: Set<String>): String {
        val base = fileName.removeSuffix(".onnx").lowercase()
            .replace(Regex("[^a-z0-9]+"), "_").trim('_').take(48).ifEmpty { "model" }
        if (base !in taken) return base
        return generateSequence(2) { it + 1 }.map { "${base}_$it" }.first { it !in taken }
    }
}

@Serializable
data class License(
    val id: String,
    val name: String,
    val url: String? = null,
    val nonCommercial: Boolean = false,
)

@Serializable
data class ModelFile(
    val name: String,
    val sha256: String,
    val sizeBytes: Long,
    val url: String? = null,
)

@Serializable
data class ModelManifest(
    val schemaVersion: Int = Spec.SCHEMA_VERSION,
    val id: String,
    val displayName: String,
    val language: String? = null,
    val pipeline: String = Spec.PIPELINE,
    val file: ModelFile,
    val recommendedThreshold: Float = 0.5f,
    val license: License? = null,
    val attribution: String? = null,
    val source: String? = null,
)

@Serializable
data class CommonFile(val role: String, val file: ModelFile)

@Serializable
data class CommonModels(
    val pipeline: String,
    val files: List<CommonFile>,
    val license: License,
    val attribution: String,
    val source: String,
) {
    fun file(role: String): ModelFile = files.first { it.role == role }.file

    companion object {
        const val MELSPECTROGRAM = "melspectrogram"
        const val EMBEDDING = "embedding"
    }
}

@Serializable
data class Catalog(val schemaVersion: Int, val common: CommonModels, val words: List<ModelManifest>)

@Serializable
data class WordSetting(val modelId: String, val enabled: Boolean = true, val threshold: Float = 0.5f)

@Serializable
data class WakeSettings(
    val schemaVersion: Int = Spec.SCHEMA_VERSION,
    val words: List<WordSetting> = emptyList(),
    val triggerFrames: Int = 1,
    val cooldownMs: Long = 2000,
) {
    fun word(id: String): WordSetting? = words.firstOrNull { it.modelId == id }

    fun with(word: WordSetting): WakeSettings =
        if (word(word.modelId) == null) copy(words = words + word)
        else copy(words = words.map { if (it.modelId == word.modelId) word else it })

    fun without(id: String): WakeSettings = copy(words = words.filterNot { it.modelId == id })
}
